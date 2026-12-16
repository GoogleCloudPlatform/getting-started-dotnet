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

using System.Net;
using System.Text.Json;
using Bookshelf.Middleware;
using Xunit;

namespace Bookshelf.Tests;

public sealed class ErrorReportingTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task ErrorsRoute_ReturnsFixedMessageAndReportsExceptionOnce(string environment)
    {
        using BookshelfAppFactory factory = new(environment);
        using HttpClient client = factory.CreateNoRedirectClient("http://localhost");

        HttpResponseMessage response = await client.GetAsync("/errors");
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(ErrorReportingMiddleware.FixedErrorMessage, body);
        Assert.DoesNotContain("intentional exception", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("BooksController", body, StringComparison.OrdinalIgnoreCase);

        IReadOnlyList<JsonDocument> entries = factory.Logs.ParseEntries();
        Assert.Single(entries);
        using JsonDocument entry = entries[0];
        Assert.Equal("ERROR", entry.RootElement.GetProperty("severity").GetString());
        Assert.Equal(
            ErrorReportingMiddleware.ReportedErrorEventType,
            entry.RootElement.GetProperty("@type").GetString());
        Assert.Contains(
            "This is an intentional exception.",
            entry.RootElement.GetProperty("message").GetString());

        JsonElement httpRequest = entry.RootElement.GetProperty("context").GetProperty("httpRequest");
        Assert.Equal("GET", httpRequest.GetProperty("method").GetString());
        Assert.Equal("http://localhost/errors", httpRequest.GetProperty("url").GetString());
    }

    [Fact]
    public async Task ExpectedClientErrors_AreNotReportedToErrorReporting()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/books/not-an-id")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/no-such-page")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.PostAsync("/logs", content: null)).StatusCode);

        Assert.Empty(factory.Logs.ParseEntries());
    }
}
