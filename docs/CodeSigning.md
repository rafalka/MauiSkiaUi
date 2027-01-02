# Code signing

How the demo and samples apps attached to each [GitHub release](https://github.com/rafalka/MauiSkiaUi/releases) are signed by [demo-publish.yml](../.github/workflows/demo-publish.yml), and how the maintainer sets it up. The NuGet packages are not part of this.

| App | Signed with | Status |
| --- | --- | --- |
| Android APK | The project's own key, in the repository's secrets | On for releases after 1.23.0; older ones have a debug key made for that one build |
| Windows zip | A certificate of the SignPath Foundation, free for open source projects | **Not active yet:** the workflow is ready, the project has to be accepted first. Until then the apps are not signed |
| Mac Catalyst zip | Nothing (Apple's Developer ID needs a paid membership) | |

## Code signing policy

The policy SignPath asks each project for. It takes effect for the Windows apps once they are signed:

- Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).
- **Signed files:** only those built from this repository (`MauiSkiaUi*.exe`, `MauiSkiaUi*.dll`), by GitHub Actions on GitHub's runners, from a release's tag. .NET, MAUI, SkiaSharp and the Windows App SDK are included as their publishers made them.
- **Roles:** author, reviewer and approver is [Rafal Kukla](https://github.com/rafalka). Changes by others come in as pull requests and are reviewed before they are merged. Each release is approved by hand before it is signed.
- **Privacy:** the apps collect nothing. They will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating them (for example by opening a link or an example that shows something from the web).

## Android: setup

Once, on your own PC (Git Bash on Windows; needs a JDK's `keytool` and `gh` signed in):

```bash
scripts/android_signing_key.sh
```

It makes a key and a random password in `~/.skiaui-signing` and sets the secrets `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS` and `ANDROID_KEY_PASSWORD`. **Back up both files:** Android updates an app only with one signed with the same key, and GitHub never shows a secret again. `--upload-only` sets the secrets again from the saved files. The script makes no second key while the repository has one; `--replace` does, for a lost key.

Without the secrets, a build for a release fails (run the script, then re-run the failed jobs); a build for artifacts only is signed with a debug key. The workflow checks each APK against the key and writes the certificate's SHA-256 to the run's summary. To check a downloaded one: `apksigner verify --print-certs <file>.apk`.

An app installed from a release up to 1.23.0 has another key: uninstall it once before installing a newer one.

## Windows: setup

Why SignPath: Windows trusts a signature only from a public certificate authority, and those cost money, except for open source projects through the [SignPath Foundation](https://signpath.org). A self-signed certificate is free too, but [Microsoft advises against it](https://learn.microsoft.com/windows/apps/package-and-deploy/code-signing-options) for apps others download: their PCs don't trust it. The publisher Windows shows is "SignPath Foundation". SmartScreen can still warn about a new file until enough people have downloaded it.

1. Publish a release with the Windows apps: SignPath signs only what has been released in that form before.
2. Turn on two-factor authentication on GitHub, read the [terms](https://signpath.org/terms) and [apply](https://signpath.org/apply) with this page as the code signing policy. They decide whether the project qualifies (among other things on its reputation, and on bundled components that are not open source, such as the Windows App SDK).
3. Once accepted, in SignPath: a project `MauiSkiaUi` for this repository, with GitHub.com as its trusted build system, and an artifact configuration `windows-app`:

   ```xml
   <?xml version="1.0" encoding="utf-8"?>
   <artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">
     <parameters>
       <parameter name="productVersion" required="true" />
     </parameters>
     <zip-file>
       <pe-file-set product-name="SkiaUi" product-version="${productVersion}">
         <include path="MauiSkiaUi*.exe" />
         <include path="MauiSkiaUi*.dll" max-matches="unbounded" />
         <for-each>
           <authenticode-sign />
         </for-each>
       </pe-file-set>
     </zip-file>
   </artifact-configuration>
   ```

4. Add the API token of a SignPath user that may submit requests as a secret (`gh` asks for it), and the organization's id as a variable, which turns the signing on:

   ```bash
   gh secret set SIGNPATH_API_TOKEN -R rafalka/MauiSkiaUi
   gh variable set SIGNPATH_ORGANIZATION_ID -R rafalka/MauiSkiaUi --body <organization id>
   ```

5. Try it without a release: set the variable `SIGNPATH_SIGNING_POLICY` to `test-signing` (a test certificate), run **Demo publish** with platform `windows` and **sign_windows** on, then delete the variable. The default policy is `release-signing`, and a release always uses it. In SignPath, allow the branches releases are started from (`devel`, `master`): a release's run belongs to its branch, though it builds the tag.
6. Link this page as "Code signing policy" on the release page too, and update the status above and the [README](../README.md)'s **Prebuilt apps**.

From then on, each release's **Sign Windows** jobs wait up to five hours for you to approve their requests on signpath.io, one per app. The other apps don't wait. Until you do, the release has no Windows apps, never unsigned ones; if the time runs out, re-run the failed jobs.
