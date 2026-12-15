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

// [START bookshelf_firestore_client]
using Google.Cloud.Firestore;

namespace Bookshelf.Models;

/// <summary>
/// Reads and writes books in a Firestore collection.
/// </summary>
public sealed class FirestoreBookStore : IBookStore
{
    private readonly FirestoreDb _firestore;
    private readonly CollectionReference _books;

    public FirestoreBookStore(
        string projectId,
        string databaseId = "(default)",
        string collectionName = "books")
    {
        _firestore = new FirestoreDbBuilder
        {
            ProjectId = projectId,
            DatabaseId = databaseId,
        }.Build();
        _books = _firestore.Collection(collectionName);
    }
    // [END bookshelf_firestore_client]

    public async Task<string> CreateAsync(
        IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, object> payload = fields.ToDictionary(
            kvp => kvp.Key,
            kvp => (object)kvp.Value);
        DocumentReference docRef = await _books.AddAsync(payload, cancellationToken);
        return docRef.Id;
    }

    public Task DeleteAsync(string id, CancellationToken cancellationToken = default) =>
        _books.Document(id).DeleteAsync(null, cancellationToken);

    public async Task<IReadOnlyList<Book>> ListAsync(
        int limit,
        string? afterBookId = null,
        CancellationToken cancellationToken = default)
    {
        Query query = _books.OrderBy("title");
        if (!string.IsNullOrEmpty(afterBookId))
        {
            DocumentSnapshot prevDocSnapshot =
                await _books.Document(afterBookId).GetSnapshotAsync(cancellationToken);
            if (prevDocSnapshot.Exists)
            {
                query = query.StartAfter(prevDocSnapshot);
            }
        }

        QuerySnapshot snapshot = await query.Limit(limit).GetSnapshotAsync(cancellationToken);
        List<Book> books = new(snapshot.Documents.Count);
        foreach (DocumentSnapshot docSnapshot in snapshot.Documents)
        {
            books.Add(Book.FromSnapshot(docSnapshot));
        }

        return books;
    }

    // [START bookshelf_firestore_client_get_book]
    public async Task<Book?> ReadAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        DocumentSnapshot snapshot =
            await _books.Document(id).GetSnapshotAsync(cancellationToken);
        if (!snapshot.Exists)
        {
            return null;
        }

        return Book.FromSnapshot(snapshot);
    }
    // [END bookshelf_firestore_client_get_book]

    public Task UpdateAsync(
        string id,
        IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken = default)
    {
        if (fields.Count == 0)
        {
            return Task.CompletedTask;
        }

        Dictionary<string, object> payload = fields.ToDictionary(
            kvp => kvp.Key,
            kvp => (object)kvp.Value);
        return _books.Document(id).SetAsync(payload, SetOptions.MergeAll, cancellationToken);
    }
}
