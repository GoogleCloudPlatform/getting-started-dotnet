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

using Bookshelf.Services;

namespace Bookshelf.Middleware;

/// <summary>
/// Rejects HTTP requests that exceed the maximum allowed request size before reading the body.
/// </summary>
public sealed class RequestSizeLimitMiddleware
{
    private readonly RequestDelegate _next;

    public RequestSizeLimitMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.ContentLength is long length
            && length > BookshelfLimits.MaxRequestBytes)
        {
            await WriteTooLargeAsync(context);
            return;
        }

        try
        {
            await _next(context);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            await WriteTooLargeAsync(context);
        }
        catch (InvalidDataException ex)
            when (ex.Message.Contains("length limit", StringComparison.OrdinalIgnoreCase))
        {
            await WriteTooLargeAsync(context);
        }
    }

    private static async Task WriteTooLargeAsync(HttpContext context)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Request is too large.");
    }
}
