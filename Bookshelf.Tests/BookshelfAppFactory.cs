// Copyright 2026 Google LLC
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

using Bookshelf.Models;
using Bookshelf.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bookshelf.Tests;

internal sealed class BookshelfAppFactory : WebApplicationFactory<Program>
{
    private readonly string _environmentName;

    public BookshelfAppFactory(string environmentName = "Production")
    {
        _environmentName = environmentName;
    }

    public FakeBookStore Books { get; } = new();

    public FakeObjectStorage Storage { get; } = new();

    public InMemoryStructuredLogWriter Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IBookStore>();
            services.RemoveAll<ICoverStore>();
            services.RemoveAll<IStructuredLogWriter>();

            services.AddSingleton<IBookStore>(Books);
            services.AddSingleton<ICoverStore>(new ImageUploader("example-project_bucket", Storage));
            services.AddSingleton<IStructuredLogWriter>(Logs);
        });
    }

    public HttpClient CreateNoRedirectClient(string baseAddress = "http://localhost") =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri(baseAddress),
        });
}
