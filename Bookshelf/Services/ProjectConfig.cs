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

using Google.Apis.Auth.OAuth2;

namespace Bookshelf.Services;

/// <summary>
/// Shared limits and environment configuration for the Bookshelf app.
/// </summary>
public static class BookshelfLimits
{
    public const int PageSize = 10;
    public const long MaxRequestBytes = 8 * 1024 * 1024;
}

/// <summary>
/// Resolves Google Cloud project, Firestore, and Cloud Storage settings from the environment.
/// </summary>
public static class ProjectConfig
{
    private static readonly Uri MetadataProjectIdUri =
        new("http://metadata.google.internal/computeMetadata/v1/project/project-id");

    public static string GetDatabaseId() =>
        GetNonEmptyEnv("FIRESTORE_DATABASE") ?? "(default)";

    public static string GetCollectionName() =>
        GetNonEmptyEnv("FIRESTORE_COLLECTION") ?? "books";

    public static string? GetBucketOverride() =>
        GetNonEmptyEnv("CLOUD_STORAGE_BUCKET");

    public static string ResolveProjectId()
    {
        string? configured = GetNonEmptyEnv("GOOGLE_CLOUD_PROJECT");
        if (configured is not null)
        {
            return configured;
        }

        try
        {
            GoogleCredential credential = GoogleCredential.GetApplicationDefault();
            if (credential.UnderlyingCredential is ServiceAccountCredential serviceAccount
                && !string.IsNullOrWhiteSpace(serviceAccount.ProjectId))
            {
                return serviceAccount.ProjectId;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            // Fall through to the Google Cloud metadata server when ADC is absent locally.
        }

        try
        {
            using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(2) };
            using HttpRequestMessage request = new(HttpMethod.Get, MetadataProjectIdUri);
            request.Headers.Add("Metadata-Flavor", "Google");
            using HttpResponseMessage response = http.Send(request);
            if (response.IsSuccessStatusCode)
            {
                string metadataProjectId = response.Content.ReadAsStringAsync()
                    .GetAwaiter()
                    .GetResult()
                    .Trim();
                if (metadataProjectId.Length > 0)
                {
                    return metadataProjectId;
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // Metadata server is only reachable on Google Cloud.
        }

        throw new InvalidOperationException(
            "Could not find a Google Cloud project ID. Set GOOGLE_CLOUD_PROJECT or run on Google Cloud.");
    }

    private static string? GetNonEmptyEnv(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
