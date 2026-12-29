using SLHomeBudgetManager.Updates;

namespace SLHomeBudgetManager.Sync.OAuth;

internal static class GooglePickerHost
{
    public static async Task<string> PickSharedFileAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (!GoogleDriveBuildConfig.IsConfigured)
        {
            throw new InvalidOperationException("Google Drive sync isn't configured in this build.");
        }

        using var server = new LoopbackServer();
        BrowserLauncher.Open(server.Origin + "/picker");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));

        while (true)
        {
            using var request = await server.WaitForRequestAsync(timeout.Token).ConfigureAwait(false);
            if (string.Equals(request.Path, "/picker", StringComparison.OrdinalIgnoreCase)
                || string.Equals(request.Path, "/", StringComparison.Ordinal))
            {
                await request.WriteHtmlAsync(BuildPage(accessToken, server.Origin)).ConfigureAwait(false);
                continue;
            }

            if (string.Equals(request.Path, "/picked", StringComparison.OrdinalIgnoreCase))
            {
                var fileId = request.QueryValue("fileId") ?? ReadFormValue(request.Body, "fileId");
                if (string.IsNullOrWhiteSpace(fileId))
                {
                    await request.WriteHtmlAsync("<p>No file was selected.</p>", 400).ConfigureAwait(false);
                    continue;
                }

                await request.WriteHtmlAsync("<p>Budget selected. You can close this tab.</p>").ConfigureAwait(false);
                return fileId;
            }

            if (string.Equals(request.Path, "/cancel", StringComparison.OrdinalIgnoreCase))
            {
                await request.WriteHtmlAsync("<p>Selection cancelled. You can close this tab.</p>").ConfigureAwait(false);
                throw new InvalidOperationException("No shared budget was selected.");
            }

            await request.WriteHtmlAsync("<p>Not found.</p>", 404).ConfigureAwait(false);
        }
    }

    private static string? ReadFormValue(string body, string name)
    {
        var pairs = body.Split('&', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < pairs.Length; i++)
        {
            var pair = pairs[i];
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            var key = eq < 0 ? pair : pair[..eq];
            if (string.Equals(Uri.UnescapeDataString(key), name, StringComparison.Ordinal))
            {
                return eq < 0 ? string.Empty : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            }
        }

        return null;
    }

    private static string BuildPage(string accessToken, string origin)
    {
        var token = JsonEscape(accessToken);
        var apiKey = JsonEscape(GoogleDriveBuildConfig.ApiKey);
        var appId = JsonEscape(GoogleDriveBuildConfig.ProjectNumber);
        return """
            <!doctype html>
            <html>
            <head>
              <meta charset="utf-8" />
              <title>Open a shared budget</title>
              <script src="https://apis.google.com/js/api.js"></script>
              <style>
                body { font-family: sans-serif; padding: 32px; color: #1C2830; }
              </style>
            </head>
            <body>
              <p>Choose the shared SL Home Budget file. This window can close after you pick it.</p>
              <script>
                const token = "
            """ + token + """
            ";
                const apiKey = "
            """ + apiKey + """
            ";
                const appId = "
            """ + appId + """
            ";
                function onPick(data) {
                  if (data.action === google.picker.Action.PICKED) {
                    const fileId = data.docs[0].id;
                    fetch('/picked?fileId=' + encodeURIComponent(fileId), { method: 'POST' });
                    document.body.innerHTML = '<p>Budget selected. You can close this tab.</p>';
                  } else if (data.action === google.picker.Action.CANCEL) {
                    fetch('/cancel', { method: 'POST' });
                    document.body.innerHTML = '<p>Selection cancelled. You can close this tab.</p>';
                  }
                }
                function createPicker() {
                  const view = new google.picker.DocsView(google.picker.ViewId.DOCS)
                    .setIncludeFolders(false)
                    .setOwnedByMe(false)
                    .setMimeTypes('application/json');
                  const picker = new google.picker.PickerBuilder()
                    .addView(view)
                    .setOAuthToken(token)
                    .setDeveloperKey(apiKey)
                    .setAppId(appId)
                    .setCallback(onPick)
                    .build();
                  picker.setVisible(true);
                }
                gapi.load('picker', { callback: createPicker });
              </script>
            </body>
            </html>
            """;
    }

    private static string JsonEscape(string value)
        => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}
