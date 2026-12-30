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

The Picker is required because the app only requests the `drive.file` scope. That scope can see files this app created, plus files the user explicitly picks.

## 3. Configure the OAuth consent screen

1. Go to **APIs & Services → OAuth consent screen** (or **Google Auth Platform → Branding / Audience**).
2. Choose **External**.
3. Fill in the app name (`SL Home Budget Manager`), support email, and developer contact email.
4. Save and continue.
5. On **Scopes**, add only:
   - `https://www.googleapis.com/auth/drive.file`
   - `openid`
   - `email`
6. `drive.file` is non-sensitive. Do **not** add full Drive scopes such as `drive` or `drive.readonly`.
7. On **Audience / Publishing status**, click **Publish app** so the consent screen is **In production**. Testing mode only works for listed test users and refresh tokens expire after 7 days.
8. Because the only Drive scope is `drive.file`, Google does not require a security review for this app.

`openid` and `email` are used only to show the connected account address in Settings.

## 4. Create a Desktop OAuth client

1. Go to **APIs & Services → Credentials**.
2. Click **Create credentials → OAuth client ID**.
3. Application type: **Desktop app**.
4. Name it `SL Home Budget Manager Desktop`.
5. Create the client and copy:
   - **Client ID**
   - **Client secret** (Google treats installed-app secrets as non-confidential)

The app uses the installed-app flow: system browser, loopback redirect to `http://127.0.0.1:<random-port>/`, and PKCE. You do not need to add authorized redirect URIs for a Desktop client.

## 5. Create an API key for Picker

1. On **Credentials**, click **Create credentials → API key**.
2. Copy the key.
3. Click **Edit API key**.
4. Under **API restrictions**, choose **Restrict key**.
5. Select **Google Picker API** only.
6. Save.

## 6. Copy the project number

1. Go to **IAM & Admin → Settings**, or the project dashboard.
2. Copy the **Project number**. This is the Picker App ID. It is not the project ID string.

## 7. Set GitHub repository secrets and variables

In the GitHub repo: **Settings → Secrets and variables → Actions**.

Create these **secrets**:

| Name | Value |
| --- | --- |
| `GOOGLE_DRIVE_CLIENT_ID` | Desktop OAuth client ID |
| `GOOGLE_DRIVE_CLIENT_SECRET` | Desktop OAuth client secret |
| `GOOGLE_DRIVE_API_KEY` | Picker-restricted API key |

Create this **variable**:

| Name | Value |
| --- | --- |
| `GOOGLE_DRIVE_PROJECT_NUMBER` | Google Cloud project number |

`.github/workflows/release.yml` injects those four values into the Native AOT publish. The next release build after you save them will include Drive sync.

## 8. Local development fallback

For a local build, copy the four values into `google-drive.local.json` at the repo root:

```json
{
  "clientId": "YOUR_DESKTOP_CLIENT_ID",
  "clientSecret": "YOUR_DESKTOP_CLIENT_SECRET",
  "apiKey": "YOUR_PICKER_API_KEY",
  "projectNumber": "YOUR_PROJECT_NUMBER"
}
```

That file is gitignored. You can also set the same names as environment variables:

- `GOOGLE_DRIVE_CLIENT_ID`
- `GOOGLE_DRIVE_CLIENT_SECRET`
- `GOOGLE_DRIVE_API_KEY`
- `GOOGLE_DRIVE_PROJECT_NUMBER`

Environment variables override `google-drive.local.json`.

## 9. Connect two computers

1. Install a build that includes the credentials.
2. On the first computer, open **Settings → Cloud Sync → Connect Google Drive** and sign in.
3. Choose **Create new shared budget**. The app creates a `SL Home Budget` folder and uploads the current local budget.
4. Click **Share with…** and enter the other person's Google email.
5. On the second computer, connect that Google account, then choose **Open a budget shared with me** and pick the shared `budget.json` file in Google Picker.

Each computer keeps a local cache, so the budget stays usable offline. Sync runs when the app opens, when you save, and when you press **Sync now**.
