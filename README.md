# IskolarTunes

## Database and host configuration

The application requires a SQL Server connection string named `DefaultConnection`. It is intentionally not stored in `appsettings.json`, because the SQL Server instance and credentials vary by environment. SSMS 22 can be used to manage the database, but the application itself also needs direct connection details for the same SQL Server instance.

For local development, store the connection string in .NET User Secrets (do not commit it):

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=<YOUR_SQL_SERVER_INSTANCE>;Database=IskolarTunesDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=false"
```

Replace `<YOUR_SQL_SERVER_INSTANCE>` with the server name shown in SSMS, including the instance name if applicable. `TrustServerCertificate=True` is intended only for local development. For deployment, configure `ConnectionStrings__DefaultConnection` through the hosting provider's secret/environment-variable settings and use the SQL Server TLS configuration appropriate for that environment.

The application disables Multiple Active Result Sets (MARS) on its EF Core connection so SQL Server can create transaction savepoints. Existing local connection strings can omit the setting.

`AllowedHosts` defaults to `localhost;127.0.0.1`. Set it to the real host name(s) for each deployed environment using the `AllowedHosts` configuration value. Do not use `*` in production unless accepting arbitrary host headers is intentional.

## Journey player, follows, catalogues and notifications

Discover uses the persistent player for its five-stop journey. Find followed artists in Library or under Your profile. Browse catalogues opens `/catalogues`. Signed-in users can open their inbox from the bell or at `/notifications`.

The dedication composer accepts a name. A personal alert requires a single matching active account with dedication alerts enabled. Artist followers with an approved profile and follows enabled can be followed back from the inbox.

For an existing SQL Server database migrated through `20261201183208_AddAdminPageManagement`, review these scripts in order in SSMS.

1. `Data/Migrations/Scripts/AddFollows.sql` creates the relationship between listeners and artists.
2. `Data/Migrations/Scripts/AddNotifications.sql` creates the inbox and its unread-count index.

Select the intended database in SSMS and check its `dbo.__EFMigrationsHistory` before running either script. Each script checks its prerequisite and skips its own migration if already applied. Player Phases 6–10 require the later AddPlayerPhasesSixToTen migration. See the [Visual Studio and SSMS 22 walkthrough](docs/PLAYER-PHASES-6-10.md) before running the updated player.

## Running locally

Install the .NET 11 SDK and start your local SQL Server instance, then configure the connection string as shown above. In Visual Studio, select **Debug** and the `http` or `https` project launch profile. From a terminal, run:

```powershell
dotnet run --launch-profile http
```

The development launch profiles explicitly enable `Database:ApplyMigrationsOnStartup`. Startup applies pending EF Core migrations before seeding roles and sample content, but **only for a local SQL Server in Development**. Use a disposable or backed-up development database, never a production database or tunnel to one. To turn automatic migrations off, set the profile flag to `false`. Nonlocal SQL Server connections, production deployments and on-demand Azure recovery do not receive automatic migrations.

If automatic migration is disabled, use Visual Studio's Package Manager Console (`Update-Database`) or the EF CLI after confirming the intended development database. For the CLI's design-time factory, set `ISKOLARTUNES_DESIGNTIME_CONNECTION` to the same local connection string, restore the tool with `dotnet tool restore --tool-manifest dotnet-tools.json`, then run `dotnet tool run dotnet-ef database update`. Never commit the connection string.

ImageSharp 4.1.4 permits Debug builds but requires a valid Six Labors license for Release builds. Supply a valid license separately rather than committing it.

## Database seeding

After applying the EF migrations, application startup idempotently ensures the `Listener`, `Artist`, and `Admin` roles and the 44 built-in genres exist. To create or promote the configured admin account locally, set its email and a strong password in User Secrets:

```powershell
dotnet user-secrets set "App:AdminEmail" "<YOUR_ADMIN_EMAIL>"
dotnet user-secrets set "Seed:AdminPassword" "<YOUR_STRONG_ADMIN_PASSWORD>"
```

If either value is missing, the app logs a warning and skips admin account creation. Existing account passwords are never reset; promoting an existing non-admin account also requires the configured password to match that account. In Development only, startup also ensures three approved demo artists, five tracks with locally generated synthetic WAV audio, a demo listener, and three dedications. Demo accounts have no password and are content fixtures, not sign-in accounts. Generated audio stays under the ignored `PrivateUploads` directory. The demo listener also receives a sample welcome notification in Development.

## External sign-in

Google, Microsoft, and GitHub sign-in are enabled only when both credentials for that provider are configured. Store credentials in User Secrets locally (never in `appsettings.json` or source control):

```powershell
dotnet user-secrets set "Authentication:Google:ClientId" "<GOOGLE_CLIENT_ID>"
dotnet user-secrets set "Authentication:Google:ClientSecret" "<GOOGLE_CLIENT_SECRET>"
dotnet user-secrets set "Authentication:Microsoft:ClientId" "<MICROSOFT_CLIENT_ID>"
dotnet user-secrets set "Authentication:Microsoft:ClientSecret" "<MICROSOFT_CLIENT_SECRET>"
dotnet user-secrets set "Authentication:GitHub:ClientId" "<GITHUB_CLIENT_ID>"
dotnet user-secrets set "Authentication:GitHub:ClientSecret" "<GITHUB_CLIENT_SECRET>"
```

Register the application’s HTTPS origin with the corresponding callback path, `/signin-google` or `/signin-github`. Listener and artist forms show only configured Google and GitHub buttons. Microsoft remains optional and hidden on these forms.

- Google requests account selection on every sign-in and linking attempt. Google controls the chooser in the current tab.
- GitHub requests `read:user` and `user:email`. A new listener with a verified, unused email selects **Create listener account** once. Later GitHub sign-ins use the linked account and respect two-factor authentication.
- When a verified GitHub email matches your existing Google-linked listener profile, choose **Connect GitHub with Google** and select the Google account you already use for that profile within five minutes. Cancellation and a different Google identity leave sign-in methods unchanged. If prompted for two-factor authentication, complete it and choose **Connect GitHub** under **Linked accounts**.
- For other matching emails, sign in with your original method. On **Linked accounts**, check the signed-in account and choose **Connect GitHub** or **Connect Google**. Matching email addresses alone never link accounts. You can also reach Linked accounts through Settings > Security > Manage. Set a password before removing the only sign-in method.
- Artist sign-up collects full name, stage name, college or department, and rights confirmation, then creates a pending Artist profile. Custom departments require the `ExpandUserCollegeDepartment` migration. Artist sign-in requires an external login already linked to an Artist account.

## Account security rollout

This change uses the existing Identity schema. Verify mail delivery on staging before publishing. Configure `Smtp__Host`, `Smtp__Port`, `Smtp__User`, `Smtp__Password` and the sender address `Smtp__From` with the host's secret settings. Check a real confirmation link on the expected HTTPS domain. CI uses disposable accounts and cannot certify production mail delivery.

- Email changes and verification requests in account settings show a delivery error if the mail server rejects the message or SMTP is unconfigured. Public registration and recovery pages keep their generic responses.
- Release and dedication notifications are active. Gig reminders, product updates and email digests are disabled until delivery is available. Previous choices are retained.
- Existing confirmed users retain their status. Unconfirmed users must request a link from either sign-in page and confirm their address. They keep their existing account and library. Do not bulk-confirm addresses. Confirm that administrators can receive mail before rollout.
- New listener and artist password registrations require confirmation. Artist approval remains separate. GitHub uses its verified email list. Google requires a verification flag. Other email addresses require confirmation by mail.
- An admin without a configured second factor must finish authenticator setup before accessing the application. Verify the code and store the ten single-use recovery codes privately, separate from the device. Test a fresh sign-in before ending the setup session. An existing admin session may require a new sign-in.
- To replace a lost device, use a recovery code at the second-factor prompt, reset the authenticator in account settings and enroll the replacement. Store the new codes. Without a device or recovery codes, use the project's verified account recovery process. There is no automatic administrator exemption.
- The next authenticated controller or Razor Page request checks account status and the current security stamp. This adds one projected user lookup to those requests. It cannot recall audio already downloaded or stop a response already in progress.

## Artist track recovery

Apply the EF migration `20261218070000_AddTrackRecovery` before running this version. Back up the database and private uploads together. Earlier permanent deletions cannot be recovered from this migration.

- **Studio → My tracks → Trash** hides a track and retains its files, likes, plays, folder entries, dedications and playlist positions. Restoring returns a draft. Publish separately when appropriate.
- **30 days** is the minimum protection period from the most recent move to Trash. There is no automatic purge. After that period the owner may type the exact deletion phrase in Trash. Open reports block permanent removal. Administrator archives and takedowns remain separate.
- Permanent removal commits the database changes and a cleanup record together. It hides and detaches linked dedications. Cleanup only removes unshared, generated upload names and their audio variants. Legacy or manually named assets require separate review. Retry failed file operations in Trash. A retry processes up to 25 pending jobs.
- Confirmed account deletion includes hidden library and listening records. An open track report blocks deletion until review. The transaction queues cleanup of unshared generated track media, including Data Saver copies. If cleanup fails, normal database initialization retries outstanding jobs for deleted owners.
- Administrator transfers move ownership of trashed tracks too. Verify both accounts, supply a reason and type `TRANSFER`. The same archive period cannot be transferred twice.
- The migration refuses to roll back while artist trash or cleanup records remain. Restore affected tracks as drafts and complete cleanup before downgrading. Never empty Trash to force a rollback.

## Administrator guide

See the [admin console and demonstration guide](docs/ADMIN-CONSOLE.md) for review queues, safe demo scenarios, dashboard definitions and the CI checks.
