// Copyright 2019 Google LLC
//
// Licensed under the Apache License, Version 2.0 (the "License"); you may not
// use this file except in compliance with the License. You may obtain a copy of
// the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS, WITHOUT
// WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the
// License for the specific language governing permissions and limitations under
// the License.

// NOTE: This is a demo app for a tutorial, not a production app. It has no
// sign-in, so anyone who can reach it can add, change, and delete books.
// Deploy it so that only you can reach it. A production app also needs
// user accounts, permissions, and limits on how much each user can upload.

// [START bookshelf_program_main]
using Bookshelf.Middleware;
using Bookshelf.Models;
using Bookshelf.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Cloud Run sets the PORT environment variable to tell this process which port to bind.
string? port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = BookshelfLimits.MaxRequestBytes;
});

builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = BookshelfLimits.MaxRequestBytes;
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    // Cloud Run terminates TLS at Google's front-end proxy, which may not connect
    // from loopback. Clear default loopback restrictions and trust a single hop.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.ForwardLimit = 1;
});

builder.Services.AddSingleton<IStructuredLogWriter, StderrStructuredLogWriter>();

// Lazily initialize Google Cloud clients on first request so unit tests can
// replace these interfaces without requiring Google Cloud credentials.
builder.Services.AddSingleton<IBookStore>(_ =>
    new FirestoreBookStore(
        ProjectConfig.ResolveProjectId(),
        ProjectConfig.GetDatabaseId(),
        ProjectConfig.GetCollectionName()));

builder.Services.AddSingleton<ICoverStore>(_ =>
    new ImageUploader(
        ProjectConfig.ResolveProjectId(),
        ProjectConfig.GetBucketOverride()));

builder.Services.AddControllersWithViews();

WebApplication app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<ErrorReportingMiddleware>();
app.UseMiddleware<RequestSizeLimitMiddleware>();
app.UseMiddleware<CrossSiteRequestGuardMiddleware>();
app.UseRouting();
app.MapControllers();

app.Run();
// [END bookshelf_program_main]

public partial class Program
{
}
