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

namespace Bookshelf.Middleware;

/// <summary>
/// Refuses state-changing requests sent from another website (CSRF defense).
/// Browsers send Sec-Fetch-Site and Origin headers that web pages cannot spoof,
/// so this check needs no session, cookie, or shared data-protection key.
/// </summary>
public sealed class CrossSiteRequestGuardMiddleware
{
    private readonly RequestDelegate _next;

    public CrossSiteRequestGuardMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (IsSafeMethod(context.Request.Method) || IsFromThisSite(context.Request))
        {
            await _next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("Cross-site request refused.");
    }

    private static bool IsSafeMethod(string method) =>
        HttpMethods.IsGet(method)
        || HttpMethods.IsHead(method)
        || HttpMethods.IsOptions(method);

    internal static bool IsFromThisSite(HttpRequest request)
    {
        // Current browsers send Sec-Fetch-Site. "same-origin" is this app,
        // and "none" is a direct visit (address bar or bookmark).
        string fetchSite = request.Headers["Sec-Fetch-Site"].ToString();
        if (!string.IsNullOrEmpty(fetchSite))
        {
            return string.Equals(fetchSite, "same-origin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fetchSite, "none", StringComparison.OrdinalIgnoreCase);
        }

        // Older browsers send Origin. Requests with neither header do not come
        // from a browser (for example, curl) and are not cross-site forgeries.
        string origin = request.Headers.Origin.ToString();
        if (string.IsNullOrEmpty(origin))
        {
            return true;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? originUri))
        {
            return false;
        }

        if ((originUri.Scheme != Uri.UriSchemeHttp && originUri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(originUri.Host)
            || !string.IsNullOrEmpty(originUri.UserInfo)
            || originUri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(originUri.Query)
            || !string.IsNullOrEmpty(originUri.Fragment))
        {
            return false;
        }

        if (!request.Host.HasValue
            || !string.Equals(originUri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string requestAuthority = NormalizeHostForScheme(request.Host, originUri.Scheme);
        return string.Equals(originUri.Authority, requestAuthority, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeHostForScheme(HostString host, string scheme)
    {
        if (host.Port is int port
            && ((scheme == Uri.UriSchemeHttp && port == 80)
                || (scheme == Uri.UriSchemeHttps && port == 443)))
        {
            return host.Host;
        }

        return host.Value ?? string.Empty;
    }
}
