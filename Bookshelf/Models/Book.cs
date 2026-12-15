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

using System.Text.RegularExpressions;
using Google.Cloud.Firestore;

namespace Bookshelf.Models;

// [START book]
/// <summary>
/// One book, as stored in a Firestore document.
/// </summary>
public sealed class Book
{
    /// <summary>
    /// The fields a visitor can set from the form, and the longest value each
    /// accepts, in UTF-8 bytes.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> FieldLimits =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["title"] = 200,
            ["author"] = 200,
            ["published_date"] = 100,
            ["description"] = 5000,
        };

    /// <summary>
    /// The text fields stored in every book document.
    /// </summary>
    public static readonly IReadOnlyList<string> TextFields =
        ["title", "author", "published_date", "description"];

    /// <summary>
    /// The Firestore field that stores the Cloud Storage object name for the cover image.
    /// </summary>
    public const string CoverField = "image_object_name";

    // Firestore generates document IDs from letters and digits up to 1,500 bytes.
    private static readonly Regex ValidBookIdPattern =
        new(@"^[A-Za-z0-9]{1,1500}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public string Id { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Author { get; init; } = string.Empty;

    public string PublishedDate { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string? CoverObjectName { get; init; }

    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id) && ValidBookIdPattern.IsMatch(id);

    public static Book FromSnapshot(DocumentSnapshot snapshot)
    {
        // A document contains only the fields written to it; fall back when a
        // field is missing or is not a string.
        Dictionary<string, object> data = snapshot.ToDictionary();
        return FromDictionary(snapshot.Id, data);
    }

    internal static Book FromDictionary(string id, IReadOnlyDictionary<string, object> data)
    {
        string ReadText(string field) =>
            data.TryGetValue(field, out object? value) && value is string text
                ? text
                : string.Empty;

        string? cover = data.TryGetValue(CoverField, out object? rawCover)
            && rawCover is string coverName
            && coverName.Length > 0
            ? coverName
            : null;

        return new Book
        {
            Id = id,
            Title = ReadText("title"),
            Author = ReadText("author"),
            PublishedDate = ReadText("published_date"),
            Description = ReadText("description"),
            CoverObjectName = cover,
        };
    }
}
// [END book]
