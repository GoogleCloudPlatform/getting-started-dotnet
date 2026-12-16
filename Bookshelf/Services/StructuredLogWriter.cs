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

namespace Bookshelf.Services;

/// <summary>
/// Writes single-line JSON structured log entries consumed by Cloud Logging and Error Reporting.
/// </summary>
public interface IStructuredLogWriter
{
    void Write(IReadOnlyDictionary<string, object?> entry);
}

/// <summary>
/// Writes structured JSON lines to standard error for Cloud Run log ingestion.
/// </summary>
public sealed class StderrStructuredLogWriter : IStructuredLogWriter
{
    private static readonly object WriteLock = new();

    public void Write(IReadOnlyDictionary<string, object?> entry)
    {
        string json = JsonSerializer.Serialize(entry);
        lock (WriteLock)
        {
            Console.Error.WriteLine(json);
            Console.Error.Flush();
        }
    }
}
