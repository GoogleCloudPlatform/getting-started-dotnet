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

namespace Bookshelf.Services;

/// <summary>
/// A stored cover image and its validated MIME type.
/// </summary>
public sealed record CoverImage(byte[] Contents, string ContentType);

/// <summary>
/// Thrown when an uploaded file fails image type or size validation.
/// </summary>
public sealed class InvalidUploadException : Exception
{
    public InvalidUploadException(string message) : base(message)
    {
    }
}

/// <summary>
/// Stores, reads, and deletes private book cover images.
/// </summary>
public interface ICoverStore
{
    Task<string> UploadAsync(Stream source, CancellationToken cancellationToken = default);

    Task<CoverImage?> ReadAsync(string objectName, CancellationToken cancellationToken = default);

    Task DeleteAsync(string objectName, CancellationToken cancellationToken = default);

    string? GetContentType(string? objectName);
}
