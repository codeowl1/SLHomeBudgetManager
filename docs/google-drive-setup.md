# Google Drive sync setup

SL Home Budget Manager can share one `budget.json` file through Google Drive. The app talks to Google with its own `HttpClient` code. Do not add Google API NuGet packages.

Drive sync stays optional. If this build has no Google credentials, **Settings → Cloud Sync** shows a muted line: `Google Drive sync isn't configured in this build.` **Connect Google Drive** stays disabled, with that same explanation as a tooltip.

## 1. Create a Google Cloud project

1. Open [Google Cloud Console](https://console.cloud.google.com/).
2. Click the project picker → **New project**.
3. Name it something like `SL Home Budget Manager`.
4. Create the project and make sure it is selected.

## 2. Enable the Drive API and Picker API

1. Go to **APIs & Services → Library**.
2. Search for **Google Drive API** and click **Enable**.
3. Search for **Google Picker API** and click **Enable**.

The Picker is required because the app only requests the `drive.file` scope. That scope can see files this app created, plus files the user explicitly picks. Opening an existing shared budget uses Google's desktop picker flow in the system browser.

## 3. Configure the OAuth consent screen

1. Go to **APIs & Services → OAuth consent screen** (or **Google Auth Platform → Branding / Audience**).
2. Choose **External**.
3. Fill in the app name (`SL Home Budget Manager`), support email, and developer contact email.
4. Save and continue.
5. On **Scopes**, add:
   - `https://www.googleapis.com/auth/drive.file`
   - `openid`
   - `email`
6. `drive.file` is non-sensitive. Do **not** add full Drive scopes such as `drive` or `drive.readonly`.
7. On **Audience / Publishing status**, click **Publish app** so the consent screen is **In production**. Testing mode only works for listed test users and refresh tokens expire after 7 days.
8. Because the only Drive scope is `drive.file`, Google does not require a security review for this app.

Creating a new shared budget uses `openid`, `email`, and `drive.file` so Settings can show the connected account. Opening a shared budget uses Google's desktop picker, which allows only `drive.file`. In that path the app reads the account address from Drive `about.get`.

## 4. Create a Desktop OAuth client

1. Go to **APIs & Services → Credentials**.
2. Click **Create credentials → OAuth client ID**.
3. Application type: **Desktop app**.
4. Name it `SL Home Budget Manager Desktop`.
5. Create the client and copy:
   - **Client ID**
   - **Client secret** (Google treats installed-app secrets as non-confidential)

The app uses the installed-app flow: system browser, loopback redirect to `http://127.0.0.1:<random-port>/`, and PKCE. You do not need to add authorized redirect URIs for a Desktop client.

The desktop picker adds `prompt=consent` and `trigger_onepick=true` to that same OAuth request and returns `picked_file_ids` on the loopback redirect. No Picker API key or project number is required.

## 5. Set GitHub repository secrets

In the GitHub repo: **Settings → Secrets and variables → Actions**.

Create these **secrets**:

| Name | Value |
| --- | --- |
| `GOOGLE_DRIVE_CLIENT_ID` | Desktop OAuth client ID |
| `GOOGLE_DRIVE_CLIENT_SECRET` | Desktop OAuth client secret |

`.github/workflows/release.yml` injects those values into the Native AOT publish. The next release build after you save them will include Drive sync.

Older repository secrets `GOOGLE_DRIVE_API_KEY` and variable `GOOGLE_DRIVE_PROJECT_NUMBER` can stay in GitHub. Current builds ignore them.

## 6. Local development fallback

For a local build, copy the client values into `google-drive.local.json` at the repo root:

```json
{
  "clientId": "YOUR_DESKTOP_CLIENT_ID",
  "clientSecret": "YOUR_DESKTOP_CLIENT_SECRET"
}
```

That file is gitignored. You can also set the same names as environment variables:

- `GOOGLE_DRIVE_CLIENT_ID`
- `GOOGLE_DRIVE_CLIENT_SECRET`

Environment variables override `google-drive.local.json`. Extra `apiKey` or `projectNumber` fields in an older local file are ignored.

## 7. Connect two computers

1. Install a build that includes the credentials.
2. On the first computer, open **Settings → Cloud Sync → Connect Google Drive**.
3. Choose **Create new shared budget**, then sign in with Google. The app creates a `SL Home Budget` folder and uploads the current local budget.
4. Click **Share with…** and enter the other person's Google email.
5. On the second computer, open **Settings → Cloud Sync → Connect Google Drive**, choose **Open a budget shared with me**, then sign in and pick the shared `budget.json` file in the browser.

The app asks whether to create or open a budget before opening the browser, so each path uses one Google consent screen. While the browser is open, **Cancel** stops the wait. Each computer keeps a local cache, so the budget stays usable offline. Sync runs when the app opens, when you save, and when you press **Sync now**.
