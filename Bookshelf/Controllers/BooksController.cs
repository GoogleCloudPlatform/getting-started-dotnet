// Copyright 2016 Google LLC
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

using System.Text;
using Bookshelf.Models;
using Bookshelf.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

namespace Bookshelf.Controllers;

/// <summary>
/// Handles HTTP routes for listing, viewing, adding, editing, and deleting books.
/// </summary>
public sealed class BooksController : Controller
{
    private readonly IBookStore _store;
    private readonly ICoverStore _covers;
    private readonly IStructuredLogWriter _logWriter;

    public BooksController(
        IBookStore store,
        ICoverStore covers,
        IStructuredLogWriter logWriter)
    {
        _store = store;
        _covers = covers;
        _logWriter = logWriter;
    }

    [HttpGet("/")]
    public async Task<IActionResult> Index(
        [FromQuery(Name = "page_token")] string? pageToken,
        CancellationToken cancellationToken)
    {
        string? afterBookId = Book.IsValidId(pageToken) ? pageToken : null;

        // Fetch one extra book to know whether a next page exists.
        IReadOnlyList<Book> fetched = await _store.ListAsync(
            BookshelfLimits.PageSize + 1,
            afterBookId,
            cancellationToken);

        bool hasMore = fetched.Count > BookshelfLimits.PageSize;
        IReadOnlyList<Book> books = hasMore
            ? fetched.Take(BookshelfLimits.PageSize).ToList()
            : fetched;
        string? nextPageToken = hasMore ? books[^1].Id : null;

        return View(new ViewModels.Books.Index
        {
            BookList = new BookList
            {
                Books = books,
                NextPageToken = nextPageToken,
            },
        });
    }

    [HttpGet("/books/{id}")]
    public async Task<IActionResult> Details([FromRoute] string id, CancellationToken cancellationToken)
    {
        Book? book = await FindBookAsync(id, cancellationToken);
        if (book is null)
        {
            return PlainText(StatusCodes.Status404NotFound, "Book not found.");
        }

        return View(book);
    }

    [HttpGet("/books/{id}/image")]
    public async Task<IActionResult> Image([FromRoute] string id, CancellationToken cancellationToken)
    {
        // Serve only objects stored by the app as covers.
        Book? book = await FindBookAsync(id, cancellationToken);
        CoverImage? cover = book?.CoverObjectName is string objectName
            ? await _covers.ReadAsync(objectName, cancellationToken)
            : null;

        if (cover is null)
        {
            return PlainText(StatusCodes.Status404NotFound, "Image not found.");
        }

        // Prevent browsers from sniffing cover bytes and keep private covers out of shared caches.
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "private, no-cache";
        return File(cover.Contents, cover.ContentType);
    }

    [HttpGet("/books/add")]
    public IActionResult AddForm() =>
        View("/Views/Books/Form.cshtml", new ViewModels.Books.Form
        {
            Action = "Add",
            FormAction = "/books/add",
            Book = new Book(),
        });

    // [START create]
    [HttpPost("/books/add")]
    public async Task<IActionResult> Add(CancellationToken cancellationToken)
    {
        (Dictionary<string, string>? fields, IFormFile? image, IActionResult? error) =
            await ParseAndValidateFormAsync(cancellationToken);
        if (error is not null)
        {
            return error;
        }

        string? coverObjectName;
        try
        {
            coverObjectName = await UploadCoverAsync(image, cancellationToken);
        }
        catch (InvalidUploadException)
        {
            return PlainText(StatusCodes.Status400BadRequest, "Invalid image upload.");
        }

        // Store every text field so every book document has the same shape.
        foreach (string field in Book.TextFields)
        {
            fields!.TryAdd(field, string.Empty);
        }

        if (coverObjectName is not null)
        {
            fields![Book.CoverField] = coverObjectName;
        }

        string bookId = await _store.CreateAsync(fields!, cancellationToken);
        return SeeOther($"/books/{bookId}");
    }
    // [END create]

    [HttpGet("/books/{id}/edit")]
    public async Task<IActionResult> EditForm([FromRoute] string id, CancellationToken cancellationToken)
    {
        Book? book = await FindBookAsync(id, cancellationToken);
        if (book is null)
        {
            return PlainText(StatusCodes.Status404NotFound, "Book not found.");
        }

        return View("/Views/Books/Form.cshtml", new ViewModels.Books.Form
        {
            Action = "Edit",
            FormAction = $"/books/{book.Id}/edit",
            Book = book,
        });
    }

    [HttpPost("/books/{id}/edit")]
    public async Task<IActionResult> Edit([FromRoute] string id, CancellationToken cancellationToken)
    {
        Book? existing = await FindBookAsync(id, cancellationToken);
        if (existing is null)
        {
            return PlainText(StatusCodes.Status404NotFound, "Book not found.");
        }

        (Dictionary<string, string>? fields, IFormFile? image, IActionResult? error) =
            await ParseAndValidateFormAsync(cancellationToken);
        if (error is not null)
        {
            return error;
        }

        string? newCoverObjectName;
        try
        {
            newCoverObjectName = await UploadCoverAsync(image, cancellationToken);
        }
        catch (InvalidUploadException)
        {
            return PlainText(StatusCodes.Status400BadRequest, "Invalid image upload.");
        }

        if (newCoverObjectName is not null)
        {
            fields![Book.CoverField] = newCoverObjectName;
        }

        // Omitted fields retain their existing Firestore values via merge update.
        await _store.UpdateAsync(existing.Id, fields!, cancellationToken);

        // Delete the previous cover only after the book points to the new one.
        if (newCoverObjectName is not null && existing.CoverObjectName is not null)
        {
            await _covers.DeleteAsync(existing.CoverObjectName, cancellationToken);
        }

        return SeeOther($"/books/{existing.Id}");
    }

    [HttpPost("/books/{id}/delete")]
    public async Task<IActionResult> Delete([FromRoute] string id, CancellationToken cancellationToken)
    {
        Book? existing = await FindBookAsync(id, cancellationToken);
        if (existing is null)
        {
            return PlainText(StatusCodes.Status404NotFound, "Book not found.");
        }

        await _store.DeleteAsync(existing.Id, cancellationToken);

        // Delete only objects stored by the app for this book.
        if (existing.CoverObjectName is not null)
        {
            await _covers.DeleteAsync(existing.CoverObjectName, cancellationToken);
        }

        return SeeOther("/");
    }

    [HttpGet("/logs")]
    public IActionResult Logs()
    {
        _logWriter.Write(new Dictionary<string, object?>
        {
            ["severity"] = "NOTICE",
            ["message"] = "Hey, you triggered a custom log entry. Good job!",
        });
        return Redirect("/");
    }

    [HttpGet("/errors")]
    public IActionResult Errors()
    {
        throw new InvalidOperationException("This is an intentional exception.");
    }

    private async Task<Book?> FindBookAsync(string id, CancellationToken cancellationToken)
    {
        if (!Book.IsValidId(id))
        {
            return null;
        }

        return await _store.ReadAsync(id, cancellationToken);
    }

    private async Task<(Dictionary<string, string>? Fields, IFormFile? Image, IActionResult? Error)>
        ParseAndValidateFormAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, string> fields = new(StringComparer.Ordinal);
        if (!Request.HasFormContentType)
        {
            return (null, null, PlainText(
                StatusCodes.Status400BadRequest,
                "Expected a form submission."));
        }

        IFormCollection form = await Request.ReadFormAsync(cancellationToken);

        // Accept only explicit allowlisted text fields to prevent mass assignment.
        foreach (KeyValuePair<string, StringValues> entry in form)
        {
            if (!Book.FieldLimits.TryGetValue(entry.Key, out int maxBytes)
                || entry.Value.Count != 1)
            {
                return (null, null, PlainText(
                    StatusCodes.Status400BadRequest,
                    "Unsupported form field."));
            }

            string value = entry.Value[0] ?? string.Empty;
            if (Encoding.UTF8.GetByteCount(value) > maxBytes)
            {
                return (null, null, PlainText(
                    StatusCodes.Status400BadRequest,
                    "A form field is too long."));
            }

            fields[entry.Key] = value;
        }

        IFormFile? image = null;
        foreach (IFormFile file in form.Files)
        {
            if (!string.Equals(file.Name, "image", StringComparison.Ordinal) || image is not null)
            {
                return (null, null, PlainText(
                    StatusCodes.Status400BadRequest,
                    "Unsupported form field."));
            }

            image = file;
        }

        return (fields, image, null);
    }

    private async Task<string?> UploadCoverAsync(
        IFormFile? image,
        CancellationToken cancellationToken)
    {
        // Browsers submit an empty filename with zero bytes when no file is selected.
        if (image is null || (string.IsNullOrEmpty(image.FileName) && image.Length == 0))
        {
            return null;
        }

        await using Stream stream = image.OpenReadStream();
        return await _covers.UploadAsync(stream, cancellationToken);
    }

    private IActionResult SeeOther(string location)
    {
        Response.Headers.Location = location;
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    private static ContentResult PlainText(int statusCode, string message) =>
        new()
        {
            StatusCode = statusCode,
            ContentType = "text/plain; charset=utf-8",
            Content = message,
        };
}
