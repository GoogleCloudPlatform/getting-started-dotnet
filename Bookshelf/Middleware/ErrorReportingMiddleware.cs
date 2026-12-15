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
using Microsoft.AspNetCore.Http.Extensions;

namespace Bookshelf.Middleware;

/// <summary>
/// Reports each unhandled exception once to Error Reporting and returns a fixed
/// plain-text 500 response without leaking exception details.
/// </summary>
public sealed class ErrorReportingMiddleware
{
    public const string ReportedErrorEventType =
        "type.googleapis.com/google.devtools.clouderrorreporting.v1beta1.ReportedErrorEvent";

    public const string FixedErrorMessage =
        "An internal error occurred. See logs for full stacktrace.";

    private readonly RequestDelegate _next;
    private readonly IStructuredLogWriter _logWriter;

    public ErrorReportingMiddleware(RequestDelegate next, IStructuredLogWriter logWriter)
    {
        _next = next;
        _logWriter = logWriter;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logWriter.Write(new Dictionary<string, object?>
            {
                ["severity"] = "ERROR",
                ["@type"] = ReportedErrorEventType,
                ["message"] = ex.ToString(),
                ["context"] = new Dictionary<string, object?>
                {
                    ["httpRequest"] = new Dictionary<string, object?>
                    {
                        ["method"] = context.Request.Method,
                        ["url"] = context.Request.GetDisplayUrl(),
                    },
                },
            });

            if (context.Response.HasStarted)
            {
                return;
            }

            // Omit exception text from the response even in Development mode so
            // request data inside an exception message cannot reflect to the browser.
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(FixedErrorMessage);
        }
    }
}
