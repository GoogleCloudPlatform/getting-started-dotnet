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

using System.Text.Json;
using Bookshelf.Models;
using Bookshelf.Services;

namespace Bookshelf.Tests;

internal sealed class FakeBookStore : IBookStore
{
    private int _nextId = 1;

    public Dictionary<string, Dictionary<string, object>> Documents { get; } =
        new(StringComparer.Ordinal);

    public int ReadCallCount { get; private set; }

    public List<string?> ListAfterTokens { get; } = [];

    public Task<string> CreateAsync(
        IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken = default)
    {
        string id = $"book{_nextId++:D4}";
        Documents[id] = fields.ToDictionary(kvp => kvp.Key, kvp => (object)kvp.Value);
        return Task.FromResult(id);
    }

    public Task<Book?> ReadAsync(string id, CancellationToken cancellationToken = default)
    {
        ReadCallCount++;
        if (!Documents.TryGetValue(id, out Dictionary<string, object>? data))
        {
            return Task.FromResult<Book?>(null);
        }

        return Task.FromResult<Book?>(Book.FromDictionary(id, data));
    }

    public Task UpdateAsync(
        string id,
        IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken = default)
    {
        if (fields.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (!Documents.TryGetValue(id, out Dictionary<string, object>? data))
        {
            data = new Dictionary<string, object>(StringComparer.Ordinal);
            Documents[id] = data;
        }

        foreach (KeyValuePair<string, string> kvp in fields)
        {
            data[kvp.Key] = kvp.Value;
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        Documents.Remove(id);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Book>> ListAsync(
        int limit,
        string? afterBookId = null,
        CancellationToken cancellationToken = default)
    {
        ListAfterTokens.Add(afterBookId);
        List<Book> sorted = Documents
            .Select(kvp => Book.FromDictionary(kvp.Key, kvp.Value))
            .OrderBy(b => b.Title, StringComparer.Ordinal)
            .ThenBy(b => b.Id, StringComparer.Ordinal)
            .ToList();

        int startIndex = 0;
        if (!string.IsNullOrEmpty(afterBookId))
        {
            int found = sorted.FindIndex(b => string.Equals(b.Id, afterBookId, StringComparison.Ordinal));
            if (found >= 0)
            {
                startIndex = found + 1;
            }
        }

        IReadOnlyList<Book> page = sorted.Skip(startIndex).Take(limit).ToList();
        return Task.FromResult(page);
    }
}

internal sealed class FakeObjectStorage : ImageUploader.IObjectStorage
{
    public Dictionary<string, (byte[] Contents, string ContentType)> Objects { get; } =
        new(StringComparer.Ordinal);

    public List<string> UploadBucketNames { get; } = [];

    public List<string> DownloadCalls { get; } = [];

    public List<string> DeleteCalls { get; } = [];

    public async Task UploadAsync(
        string bucketName,
        string objectName,
        string contentType,
        Stream source,
        CancellationToken cancellationToken)
    {
        UploadBucketNames.Add(bucketName);
        using MemoryStream ms = new();
        await source.CopyToAsync(ms, cancellationToken);
        Objects[objectName] = (ms.ToArray(), contentType);
    }

    public Task<byte[]?> DownloadAsync(
        string bucketName,
        string objectName,
        CancellationToken cancellationToken)
    {
        DownloadCalls.Add(objectName);
        return Task.FromResult(
            Objects.TryGetValue(objectName, out (byte[] Contents, string ContentType) stored)
                ? stored.Contents
                : null);
    }

    public Task DeleteAsync(
        string bucketName,
        string objectName,
        CancellationToken cancellationToken)
    {
        DeleteCalls.Add(objectName);
        Objects.Remove(objectName);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryStructuredLogWriter : IStructuredLogWriter
{
    private readonly object _lock = new();
    private readonly List<string> _lines = [];

    public void Write(IReadOnlyDictionary<string, object?> entry)
    {
        string json = JsonSerializer.Serialize(entry);
        lock (_lock)
        {
            _lines.Add(json);
        }
    }

    public IReadOnlyList<JsonDocument> ParseEntries()
    {
        lock (_lock)
        {
            return _lines.Select(line => JsonDocument.Parse(line)).ToList();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _lines.Clear();
        }
    }
}

internal static class TestImages
{
    public static readonly byte[] Png =
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    public static readonly byte[] Jpeg =
        [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];

    public static readonly byte[] Gif87a =
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7', (byte)'a', 0x01, 0x00];

    public static readonly byte[] Gif89a =
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 0x01, 0x00];

    public static readonly byte[] WebP =
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', 0x00, 0x00, 0x00, 0x00, (byte)'W', (byte)'E', (byte)'B', (byte)'P'];
}
