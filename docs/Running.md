# Local operation and configuration

## Data and privacy

The SDK launch profile creates `src/Rally/App_Data/demo/`. The published Windows launcher uses `LocalData/` beside the launcher. Both locations contain the database, local data protection keys and mail previews. Treat these folders as private. Never commit them.

To start the demo again with fresh bookings, stop the server and rename the demo data directory to a backup name. Restart the app. The seed data is created on the first run and includes 14 days of sample sessions. Regular restarts preserve edits.

For a separate instance without the demo shortcuts, run the command below from the solution directory. The default data path for this mode is `src/Rally/App_Data/club/`.

```sh
dotnet run --project src/Rally --no-launch-profile -- --urls http://localhost:5180
```

The environment variable `DataDirectory` overrides the data path. Never point the demo and non-demo modes at the same directory. A non-demo manager can be provisioned by setting `Admin__Email` and `Admin__Password` to new credentials before the first start. Use a unique passphrase of at least 10 characters. Remove the bootstrap settings after setup. An existing player cannot be promoted through this setting.

## Email

Open the local `mail/` directory a few seconds after confirming, moving or cancelling a booking. Each .eml file is a complete message that can be opened in an email client or text editor. In demo mode email always stays on disk. Outside demo mode you can supply `Mail__Host`, `Mail__Port` (default 587), `Mail__Username`, `Mail__Password` and `Mail__From` for an SMTP server with STARTTLS. With no host the worker uses local delivery.

## Optional Stripe sandbox

Pay at the club works with no configuration. To try hosted test checkout in the SDK development profile, use local user secrets. Replace the example value with your own test secret. Keep keys out of the repository.

```sh
dotnet user-secrets set "Stripe:SecretKey" "YOUR_TEST_SECRET" --project src/Rally
dotnet user-secrets set "Stripe:ReturnOrigin" "http://localhost:5180" --project src/Rally
```

Restart Rally and look for **Pay online (test)** under My bookings. The return origin must match the address you use. Only keys beginning with `sk_test_` enable checkout. The return URL must use HTTPS or a loopback HTTP address. For a different launch mode, set `Stripe__SecretKey` and `Stripe__ReturnOrigin` instead. Never put a key into JavaScript.

Checkout uses the server-side booking amount. The app queries Stripe directly after the redirect and periodically while a session is open. A paid result is accepted only for the saved session, reference, currency and amount. Close a pending checkout before cancelling. If a paid booking is cancelled, staff must arrange the refund separately before marking it recorded. See [Stripe’s Checkout API](https://docs.stripe.com/api/checkout/sessions/create?lang=dotnet).

The automated tests substitute a local HTTP handler. They do not contact Stripe. No payment account is included.

## Development

The project includes the initial EF Core migration. After changing a model, restore the tool and add a named migration. Review the generated changes before starting the application. Startup applies pending migrations.

```sh
dotnet tool restore
dotnet ef migrations add DescribeYourChange --project src/Rally
dotnet test Rally.sln
```

The CI workflow restores, builds, tests and publishes on push and pull requests. To create a portable framework-dependent server build manually, run `dotnet publish src/Rally -c Release -o artifacts`. Run the resulting DLL from the output directory with a suitable ASP.NET Core runtime and your non-demo configuration.

## Before a real public deployment

Keep the local demo behind loopback. The demo includes a one-click administrator and uses HTTP locally. For a public deployment, disable demo mode, configure a real host allowlist and TLS, protect the key directory at rest, review proxy and cookie settings, add account verification and recovery, define retention and backup procedures, monitor worker failures and load-test the chosen database. The supplied container configuration is for local evaluation.
