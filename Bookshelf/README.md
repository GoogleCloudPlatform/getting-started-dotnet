# Getting started with .NET on Google Cloud

This directory contains the Bookshelf ASP.NET Core application used in the
[Get started with .NET][getting-started] tutorial. The app stores books in
Firestore and cover images in Cloud Storage.

Note: Bookshelf is a demo app, not a production app. It has no sign-in, so
anyone who can reach the app can add, change, and delete books. Deploy it so
that only you can reach it. A production app also needs user accounts,
permissions, and limits on how much each user can upload.

## Requirements

*   .NET 10 SDK.
*   A Google Cloud project with a Firestore database in Native mode and a
    Cloud Storage bucket named `PROJECT_ID_bucket`.

## Run the app locally

```sh
GOOGLE_CLOUD_PROJECT=PROJECT_ID dotnet run
```

Replace `PROJECT_ID` with your Google Cloud project ID. Open
`http://localhost:8080` in a browser.

The app reads these environment variables. All of them are optional when
running on Google Cloud.

| Variable | Purpose | Default |
|---|---|---|
| `GOOGLE_CLOUD_PROJECT` | The project that holds the database and the bucket. | Detected from credentials or metadata |
| `FIRESTORE_DATABASE` | The Firestore database. | `(default)` |
| `FIRESTORE_COLLECTION` | The collection that holds the books. | `books` |
| `CLOUD_STORAGE_BUCKET` | The Cloud Storage bucket that holds cover images. | `PROJECT_ID_bucket` |
| `PORT` | The TCP port the HTTP server binds on `0.0.0.0`. | `8080` |

## Deploy to Cloud Run

Deploy the app from source with Google Cloud Buildpacks (which detects .NET 10 from `Bookshelf.csproj`) as a private Cloud Run service:

```sh
gcloud run deploy bookshelf \
  --region us-central1 \
  --no-allow-unauthenticated \
  --set-env-vars="GOOGLE_CLOUD_PROJECT=PROJECT_ID" \
  --source .
```

Start an authenticated local proxy to open the service in your browser:

```sh
gcloud run services proxy bookshelf --region us-central1 --port 8080
```

## How the code is organized

*   `Program.cs` configures the ASP.NET Core host, port binding, request
    limits, middleware pipeline, and Google Cloud clients.
*   `Controllers/BooksController.cs` handles the HTTP routes and validates form
    inputs.
*   `Models/Book.cs` and `Models/FirestoreBookStore.cs` read and write book
    documents in Firestore.
*   `Services/ImageUploader.cs` validates, stores, reads, and deletes private
    cover images in Cloud Storage.
*   `Middleware/` enforces request size limits, rejects cross-site form posts,
    and writes structured Error Reporting entries.
*   `Views/` contains the Razor page templates.
*   `.gcloudignore` excludes local build artifacts and documentation when
    deploying from source with Google Cloud Buildpacks.

## Cover images

The app stores each cover image in the private bucket and serves it to the
browser from `/books/BOOK_ID/image` with `X-Content-Type-Options: nosniff`. The
bucket and its objects stay private.

Uploads are limited to JPEG, PNG, GIF, and WebP images of up to 2 MiB, detected
from the file contents rather than the filename or browser `Content-Type`
header.

If a request fails after the app stores a cover, for example because Firestore
is unavailable, the uploaded object can remain in the bucket with no book
referencing it.

## Forms from other websites

The app rejects state-changing requests sent from another website (cross-site
request forgery). `CrossSiteRequestGuardMiddleware` checks the `Sec-Fetch-Site`
and `Origin` headers sent by browsers.

## Logs and errors

The app writes log entries as single-line JSON objects on standard error.
`/logs` writes an entry with severity `NOTICE`. `/errors` throws an exception,
and `ErrorReportingMiddleware` writes one `ReportedErrorEvent` entry for Error
Reporting. The 500 response returned to the browser never includes exception
text or stack traces.

## Stylesheet

The pages load the [Bootstrap][bootstrap] 3.3.2 stylesheet from a content
delivery network. Bootstrap is a third-party library that is not part of this
repository. The `integrity` attribute in `Views/Shared/_Layout.cshtml` instructs
the browser to reject the file if its contents change.

## Run the tests

The unit and HTTP integration tests in `../Bookshelf.Tests` run without Google
Cloud credentials:

```sh
dotnet test ../Bookshelf.Tests/Bookshelf.Tests.csproj
```

## Contributing

See [CONTRIBUTING.md](../CONTRIBUTING.md).

## License

Apache 2.0 - See [LICENSE](../LICENSE).

[getting-started]: https://cloud.google.com/dotnet/docs/getting-started
[bootstrap]: https://getbootstrap.com/docs/3.3/
