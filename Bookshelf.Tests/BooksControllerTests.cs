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
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bookshelf.Models;
using Bookshelf.Services;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Bookshelf.Tests;

public sealed class BooksControllerTests
{
    private const string ExpectedStylesheet =
        "<link rel=\"stylesheet\" href=\"https://maxcdn.bootstrapcdn.com/bootstrap/3.3.2/css/bootstrap.min.css\" " +
        "integrity=\"sha384-Tfj13fqQQqqzQFuaZ81WDzmmOU610WeS08VMuHmElK5oI2f7NwojuL6VupYXR/jK\" crossorigin=\"anonymous\">";

    [Fact]
    public async Task HomePage_ShowsEmptyMessageWhenNoBooksExist()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        HttpResponseMessage response = await client.GetAsync("/");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("No books found", html);
        Assert.DoesNotContain("placekitten", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Add_StoresAllTextFieldsAndRedirectsToBookDetails()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        using FormUrlEncodedContent form = new(new Dictionary<string, string>
        {
            ["title"] = "Moby Dick",
            ["author"] = "Herman Melville",
        });

        HttpResponseMessage post = await client.PostAsync("/books/add", form);
        Assert.Equal(HttpStatusCode.SeeOther, post.StatusCode);
        string location = post.Headers.Location!.ToString();
        Assert.StartsWith("/books/", location);

        string bookId = location["/books/".Length..];
        Assert.True(factory.Books.Documents.TryGetValue(bookId, out Dictionary<string, object>? doc));
        Assert.Equal("Moby Dick", doc["title"]);
        Assert.Equal("Herman Melville", doc["author"]);
        Assert.Equal(string.Empty, doc["published_date"]);
        Assert.Equal(string.Empty, doc["description"]);
        Assert.False(doc.ContainsKey(Book.CoverField));

        HttpResponseMessage details = await client.GetAsync(location);
        string html = await details.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Contains("Moby Dick", html);
        Assert.Contains("Herman Melville", html);
        Assert.DoesNotContain("<img", html);
    }

    [Fact]
    public async Task Add_AcceptsEmptyFormSubmission()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();
        using FormUrlEncodedContent emptyForm = new(Array.Empty<KeyValuePair<string, string>>());

        HttpResponseMessage response = await client.PostAsync("/books/add", emptyForm);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.Single(factory.Books.Documents);
    }

    [Fact]
    public async Task AddAndEdit_RejectNonFormPostWith400()
    {
        using BookshelfAppFactory factory = new();
        string existingId = await factory.Books.CreateAsync(new Dictionary<string, string>
        {
            ["title"] = "Existing",
        });
        using HttpClient client = factory.CreateNoRedirectClient();

        foreach (string path in new[] { "/books/add", $"/books/{existingId}/edit" })
        {
            HttpResponseMessage emptyResp = await client.PostAsync(path, content: null);
            Assert.Equal(HttpStatusCode.BadRequest, emptyResp.StatusCode);
            Assert.Equal("Expected a form submission.", await emptyResp.Content.ReadAsStringAsync());

            using StringContent json = new("{\"title\":\"Ignored\"}", Encoding.UTF8, "application/json");
            HttpResponseMessage jsonResp = await client.PostAsync(path, json);
            Assert.Equal(HttpStatusCode.BadRequest, jsonResp.StatusCode);
        }

        Assert.Single(factory.Books.Documents);
        Assert.Equal("Existing", factory.Books.Documents[existingId]["title"]);
    }

    [Theory]
    [InlineData("doesNotExist123")]
    [InlineData("bad-id-with-dashes")]
    [InlineData("bad.id")]
    public async Task UnknownOrInvalidBookId_Returns404(string id)
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        HttpResponseMessage get = await client.GetAsync($"/books/{id}");
        HttpResponseMessage editGet = await client.GetAsync($"/books/{id}/edit");
        HttpResponseMessage editPost = await client.PostAsync($"/books/{id}/edit", content: null);
        HttpResponseMessage deletePost = await client.PostAsync($"/books/{id}/delete", content: null);

        foreach (HttpResponseMessage response in new[] { get, editGet, editPost, deletePost })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        if (!Book.IsValidId(id))
        {
            Assert.Equal(0, factory.Books.ReadCallCount);
        }
    }

    [Fact]
    public async Task BookIdLongerThanFirestoreLimit_Returns404WithoutQueryingStore()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();
        string longId = new('a', 1501);

        HttpResponseMessage response = await client.GetAsync($"/books/{longId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, factory.Books.ReadCallCount);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    public async Task List_HasNoMoreLinkWhenNoAdditionalPageExists(int count)
    {
        using BookshelfAppFactory factory = new();
        for (int i = 0; i < count; i++)
        {
            await factory.Books.CreateAsync(new Dictionary<string, string>
            {
                ["title"] = $"Book {i:D2}",
            });
        }

        using HttpClient client = factory.CreateNoRedirectClient();
        string html = await client.GetStringAsync("/");

        Assert.DoesNotContain("?page_token=", html);
    }

    [Fact]
    public async Task List_PagesThroughBooksWithoutSkippingDuplicateTitles()
    {
        using BookshelfAppFactory factory = new();
        for (int i = 0; i < 12; i++)
        {
            await factory.Books.CreateAsync(new Dictionary<string, string>
            {
                ["title"] = "Duplicate Title",
                ["author"] = $"Author {i:D2}",
            });
        }

        using HttpClient client = factory.CreateNoRedirectClient();
        string page1 = await client.GetStringAsync("/");
        Match tokenMatch = Regex.Match(page1, @"\?page_token=([A-Za-z0-9]+)");
        Assert.True(tokenMatch.Success);

        string page2 = await client.GetStringAsync($"/?page_token={tokenMatch.Groups[1].Value}");
        Assert.Contains("Author 10", page2);
        Assert.Contains("Author 11", page2);
        Assert.DoesNotContain("?page_token=", page2);
    }

    [Fact]
    public async Task List_UnusablePageTokenDoesNotReachFirestore()
    {
        using BookshelfAppFactory factory = new();
        await factory.Books.CreateAsync(new Dictionary<string, string> { ["title"] = "First" });

        using HttpClient client = factory.CreateNoRedirectClient();
        string html = await client.GetStringAsync("/?page_token=../invalid");

        Assert.Contains("First", html);
        Assert.Single(factory.Books.ListAfterTokens);
        Assert.Null(factory.Books.ListAfterTokens[0]);
    }

    [Fact]
    public async Task CoverImage_IsStoredPrivatelyAndServedByAppWithNoSniff()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        string bookId = await CreateBookWithCoverAsync(
            client,
            "Moby Dick",
            "../../evil.html",
            "text/html",
            TestImages.Png);

        string storedObjectName = (string)factory.Books.Documents[bookId][Book.CoverField];
        Assert.Matches(@"^[0-9a-f]{32}\.png$", storedObjectName);
        Assert.Equal("image/png", factory.Storage.Objects[storedObjectName].ContentType);

        HttpResponseMessage imgResponse = await client.GetAsync($"/books/{bookId}/image");
        Assert.Equal(HttpStatusCode.OK, imgResponse.StatusCode);
        Assert.Equal("image/png", imgResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", imgResponse.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.NotNull(imgResponse.Headers.CacheControl);
        Assert.True(imgResponse.Headers.CacheControl.Private);
        Assert.True(imgResponse.Headers.CacheControl.NoCache);
        Assert.Equal(TestImages.Png, await imgResponse.Content.ReadAsByteArrayAsync());

        string detailsHtml = await client.GetStringAsync($"/books/{bookId}");
        Assert.Contains($"src=\"/books/{bookId}/image?v={storedObjectName}\"", detailsHtml);
        Assert.Contains("alt=\"Moby Dick\"", detailsHtml);

        string listHtml = await client.GetStringAsync("/");
        Assert.Contains($"src=\"/books/{bookId}/image?v={storedObjectName}\"", listHtml);
        Assert.Contains("alt=\"\"", listHtml);
    }

    [Fact]
    public async Task Edit_KeepsOmittedFieldsAndDeletesReplacedCover()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        string bookId = await CreateBookWithCoverAsync(
            client,
            "Original",
            "first.png",
            "image/png",
            TestImages.Png);
        string firstCover = (string)factory.Books.Documents[bookId][Book.CoverField];

        // Edit without uploading a file keeps the existing cover and omitted author.
        using FormUrlEncodedContent textOnly = new(new Dictionary<string, string>
        {
            ["title"] = "Updated",
        });
        HttpResponseMessage editText = await client.PostAsync($"/books/{bookId}/edit", textOnly);
        Assert.Equal(HttpStatusCode.SeeOther, editText.StatusCode);
        Assert.Equal("Updated", factory.Books.Documents[bookId]["title"]);
        Assert.Equal(firstCover, factory.Books.Documents[bookId][Book.CoverField]);
        Assert.True(factory.Storage.Objects.ContainsKey(firstCover));

        // Replacing the cover deletes the old object after updating the book.
        using MultipartFormDataContent replaceForm = BuildMultipartForm(
            new Dictionary<string, string> { ["title"] = "Updated With Cover" },
            ("second.jpg", "image/jpeg", TestImages.Jpeg));
        HttpResponseMessage editCover = await client.PostAsync($"/books/{bookId}/edit", replaceForm);
        Assert.Equal(HttpStatusCode.SeeOther, editCover.StatusCode);

        string secondCover = (string)factory.Books.Documents[bookId][Book.CoverField];
        Assert.NotEqual(firstCover, secondCover);
        Assert.False(factory.Storage.Objects.ContainsKey(firstCover));
        Assert.True(factory.Storage.Objects.ContainsKey(secondCover));
    }

    [Fact]
    public async Task Delete_RequiresPostRemovesBookAndCoverAndReturns303()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        string bookId = await CreateBookWithCoverAsync(
            client,
            "Delete Me",
            "cover.png",
            "image/png",
            TestImages.Png);
        string coverName = (string)factory.Books.Documents[bookId][Book.CoverField];

        HttpResponseMessage getDelete = await client.GetAsync($"/books/{bookId}/delete");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, getDelete.StatusCode);
        Assert.True(factory.Books.Documents.ContainsKey(bookId));

        HttpResponseMessage postDelete = await client.PostAsync($"/books/{bookId}/delete", content: null);
        Assert.Equal(HttpStatusCode.SeeOther, postDelete.StatusCode);
        Assert.Equal("/", postDelete.Headers.Location?.ToString());
        Assert.False(factory.Books.Documents.ContainsKey(bookId));
        Assert.False(factory.Storage.Objects.ContainsKey(coverName));
    }

    [Fact]
    public async Task NonCoverObjectInDocument_IsNeitherServedNorDeleted()
    {
        using BookshelfAppFactory factory = new();
        factory.Storage.Objects["private-backup.txt"] = (Encoding.UTF8.GetBytes("secret"), "text/plain");
        string bookId = await factory.Books.CreateAsync(new Dictionary<string, string>
        {
            ["title"] = "Tampered",
            [Book.CoverField] = "private-backup.txt",
        });

        using HttpClient client = factory.CreateNoRedirectClient();
        HttpResponseMessage img = await client.GetAsync($"/books/{bookId}/image");
        Assert.Equal(HttpStatusCode.NotFound, img.StatusCode);
        Assert.Empty(factory.Storage.DownloadCalls);

        HttpResponseMessage del = await client.PostAsync($"/books/{bookId}/delete", content: null);
        Assert.Equal(HttpStatusCode.SeeOther, del.StatusCode);
        Assert.True(factory.Storage.Objects.ContainsKey("private-backup.txt"));
        Assert.Empty(factory.Storage.DeleteCalls);
    }

    [Theory]
    [InlineData("image_url", "javascript:alert(1)")]
    [InlineData("ImageUrl", "javascript:alert(1)")]
    [InlineData("Book.ImageUrl", "javascript:alert(1)")]
    [InlineData("image_object_name", "00000000000000000000000000000000.png")]
    [InlineData("id", "customid")]
    public async Task AddAndEdit_RejectUnsupportedFieldsWithoutStoringCover(string field, string value)
    {
        using BookshelfAppFactory factory = new();
        string existingId = await factory.Books.CreateAsync(new Dictionary<string, string>
        {
            ["title"] = "Existing",
        });

        using HttpClient client = factory.CreateNoRedirectClient();

        using MultipartFormDataContent addForm = BuildMultipartForm(
            new Dictionary<string, string> { ["title"] = "Test", [field] = value },
            ("cover.png", "image/png", TestImages.Png));
        HttpResponseMessage addResp = await client.PostAsync("/books/add", addForm);
        Assert.Equal(HttpStatusCode.BadRequest, addResp.StatusCode);
        Assert.Equal("Unsupported form field.", await addResp.Content.ReadAsStringAsync());
        Assert.Empty(factory.Storage.Objects);

        using MultipartFormDataContent editForm = BuildMultipartForm(
            new Dictionary<string, string> { [field] = value },
            ("cover.png", "image/png", TestImages.Png));
        HttpResponseMessage editResp = await client.PostAsync($"/books/{existingId}/edit", editForm);
        Assert.Equal(HttpStatusCode.BadRequest, editResp.StatusCode);
        Assert.Equal("Unsupported form field.", await editResp.Content.ReadAsStringAsync());
        Assert.Empty(factory.Storage.Objects);
    }

    [Fact]
    public async Task DuplicateFormField_IsRejected()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        using FormUrlEncodedContent content = new(new KeyValuePair<string, string>[]
        {
            new("title", "First"),
            new("title", "Second"),
        });

        HttpResponseMessage response = await client.PostAsync("/books/add", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Unsupported form field.", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("title", 200)]
    [InlineData("author", 200)]
    [InlineData("published_date", 100)]
    [InlineData("description", 5000)]
    public async Task FieldLengthLimits_EnforcedInUtf8Bytes(string field, int maxBytes)
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        using FormUrlEncodedContent okContent = new(new Dictionary<string, string>
        {
            [field] = new('a', maxBytes),
        });
        HttpResponseMessage ok = await client.PostAsync("/books/add", okContent);
        Assert.Equal(HttpStatusCode.SeeOther, ok.StatusCode);

        using FormUrlEncodedContent tooLongContent = new(new Dictionary<string, string>
        {
            [field] = new('a', maxBytes + 1),
        });
        HttpResponseMessage tooLong = await client.PostAsync("/books/add", tooLongContent);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("A form field is too long.", await tooLong.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FieldLength_CountsMultiByteUtf8Characters()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        // 51 four-byte characters = 204 UTF-8 bytes (> 200 byte title limit).
        string multiByte = string.Concat(Enumerable.Repeat("\U0001F4D6", 51));
        using FormUrlEncodedContent content = new(new Dictionary<string, string>
        {
            ["title"] = multiByte,
        });

        HttpResponseMessage response = await client.PostAsync("/books/add", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("A form field is too long.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task InvalidImageUpload_RejectedWithoutReflectingFilename()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        using MultipartFormDataContent form = BuildMultipartForm(
            new Dictionary<string, string> { ["title"] = "Bad Cover" },
            ("<script>alert(1)</script>.html", "image/png", Encoding.UTF8.GetBytes("<html>not an image</html>")));

        HttpResponseMessage response = await client.PostAsync("/books/add", form);
        string body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Invalid image upload.", body);
        Assert.DoesNotContain("<script>", body);
        Assert.Empty(factory.Storage.Objects);
        Assert.Empty(factory.Books.Documents);
    }

    [Fact]
    public async Task RequestExceedingMaxRequestLimit_Returns413()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        byte[] oversized = new byte[BookshelfLimits.MaxRequestBytes + 1024];
        using ByteArrayContent content = new(oversized);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        HttpResponseMessage response = await client.PostAsync("/books/add", content);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Pages_EscapeStoredHtmlAndLoadSingleSriStylesheetWithNoScriptsOrCookies()
    {
        using BookshelfAppFactory factory = new();
        string bookId = await factory.Books.CreateAsync(new Dictionary<string, string>
        {
            ["title"] = "<script>alert(1)</script>",
            ["author"] = "<img src=x onerror=alert(2)>",
            ["published_date"] = "2026",
            ["description"] = "<b>bold</b>",
        });

        using HttpClient client = factory.CreateNoRedirectClient();
        foreach (string path in new[] { "/", "/books/add", $"/books/{bookId}", $"/books/{bookId}/edit" })
        {
            HttpResponseMessage response = await client.GetAsync(path);
            string html = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(ExpectedStylesheet, html);
            Assert.Contains(".media-left img", html);
            Assert.Single(Regex.Matches(html, "<link\\b"));
            Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }

        string detailsHtml = await client.GetStringAsync($"/books/{bookId}");
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", detailsHtml);
        Assert.DoesNotContain("<img src=x", detailsHtml);
    }

    [Theory]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    [InlineData("Sec-Fetch-Site", "same-site")]
    [InlineData("Origin", "https://evil.example")]
    [InlineData("Origin", "http://localhost:9090")]
    [InlineData("Origin", "http://localhost.attacker.example:8080")]
    [InlineData("Origin", "null")]
    public async Task CrossSiteMutations_AreRefusedWith403(string headerName, string headerValue)
    {
        using BookshelfAppFactory factory = new();
        string bookId = await factory.Books.CreateAsync(new Dictionary<string, string>
        {
            ["title"] = "Protected",
        });

        using HttpClient client = factory.CreateNoRedirectClient("http://localhost:8080");

        foreach (string path in new[] { "/books/add", $"/books/{bookId}/edit", $"/books/{bookId}/delete" })
        {
            using HttpRequestMessage request = new(HttpMethod.Post, path);
            request.Headers.TryAddWithoutValidation(headerName, headerValue);
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["title"] = "Forged",
            });

            HttpResponseMessage response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("text/plain; charset=utf-8", response.Content.Headers.ContentType?.ToString());
            Assert.Equal("Cross-site request refused.", await response.Content.ReadAsStringAsync());
        }

        Assert.Equal("Protected", factory.Books.Documents[bookId]["title"]);
    }

    [Theory]
    [InlineData("Sec-Fetch-Site", "same-origin")]
    [InlineData("Sec-Fetch-Site", "none")]
    [InlineData("Origin", "http://LOCALHOST:8080")]
    public async Task SameSiteMutations_AreAllowed(string headerName, string headerValue)
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient("http://localhost:8080");

        using HttpRequestMessage request = new(HttpMethod.Post, "/books/add");
        request.Headers.TryAddWithoutValidation(headerName, headerValue);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["title"] = "Allowed",
        });

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
    }

    [Fact]
    public async Task OriginSchemeMismatch_IsRefusedWith403()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient("http://localhost:8080");

        using HttpRequestMessage request = new(HttpMethod.Post, "/books/add");
        request.Headers.TryAddWithoutValidation("Origin", "https://localhost:8080");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["title"] = "Wrong Scheme" });

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(factory.Books.Documents);
    }

    [Fact]
    public async Task ForwardedHttpsProto_MatchesHttpsOriginAndRejectsHttpOrigin()
    {
        using BookshelfAppFactory factory = new();

        async Task<int> PostWithForwardedProtoAsync(string origin, string title)
        {
            byte[] body = Encoding.UTF8.GetBytes($"title={Uri.EscapeDataString(title)}");
            HttpContext context = await factory.Server.SendAsync(ctx =>
            {
                ctx.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
                ctx.Request.Method = HttpMethods.Post;
                ctx.Request.Scheme = "http";
                ctx.Request.Host = new HostString("bookshelf.example");
                ctx.Request.Path = "/books/add";
                ctx.Request.ContentType = "application/x-www-form-urlencoded";
                ctx.Request.ContentLength = body.Length;
                ctx.Request.Body = new MemoryStream(body);
                ctx.Request.Headers["X-Forwarded-Proto"] = "https";
                ctx.Request.Headers.Origin = origin;
            });
            return context.Response.StatusCode;
        }

        Assert.Equal(
            StatusCodes.Status403Forbidden,
            await PostWithForwardedProtoAsync("http://bookshelf.example", "Downgraded"));
        Assert.Equal(
            StatusCodes.Status303SeeOther,
            await PostWithForwardedProtoAsync("https://bookshelf.example", "Allowed"));
    }

    [Fact]
    public async Task CrossSiteGetRead_IsAllowed()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        using HttpRequestMessage request = new(HttpMethod.Get, "/");
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        HttpResponseMessage response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task LogsRoute_WritesNoticeEntryAndRedirectsToHome()
    {
        using BookshelfAppFactory factory = new();
        using HttpClient client = factory.CreateNoRedirectClient();

        HttpResponseMessage response = await client.GetAsync("/logs");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.ToString());
        Assert.False(response.Headers.Contains("Set-Cookie"));

        IReadOnlyList<JsonDocument> entries = factory.Logs.ParseEntries();
        Assert.Single(entries);
        using JsonDocument entry = entries[0];
        Assert.Equal("NOTICE", entry.RootElement.GetProperty("severity").GetString());
        Assert.Equal(
            "Hey, you triggered a custom log entry. Good job!",
            entry.RootElement.GetProperty("message").GetString());

        HttpResponseMessage postLogs = await client.PostAsync("/logs", content: null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, postLogs.StatusCode);
    }

    private static async Task<string> CreateBookWithCoverAsync(
        HttpClient client,
        string title,
        string filename,
        string contentType,
        byte[] bytes)
    {
        using MultipartFormDataContent form = BuildMultipartForm(
            new Dictionary<string, string> { ["title"] = title },
            (filename, contentType, bytes));

        HttpResponseMessage response = await client.PostAsync("/books/add", form);
        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        string location = response.Headers.Location!.ToString();
        return location["/books/".Length..];
    }

    private static MultipartFormDataContent BuildMultipartForm(
        IReadOnlyDictionary<string, string> fields,
        (string FileName, string ContentType, byte[] Bytes)? image = null)
    {
        MultipartFormDataContent content = new();
        foreach (KeyValuePair<string, string> field in fields)
        {
            content.Add(new StringContent(field.Value, Encoding.UTF8), field.Key);
        }

        if (image is (string fileName, string contentType, byte[] bytes))
        {
            ByteArrayContent fileContent = new(bytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            content.Add(fileContent, "image", fileName);
        }

        return content;
    }
}
