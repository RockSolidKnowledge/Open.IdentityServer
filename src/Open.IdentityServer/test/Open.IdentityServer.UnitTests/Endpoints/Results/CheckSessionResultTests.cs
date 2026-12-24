// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.


using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwesomeAssertions;
using Open.IdentityServer.Configuration;
using Open.IdentityServer.Endpoints.Results;
using Open.IdentityServer.Extensions;
using Open.IdentityServer.Models;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Open.IdentityServer.UnitTests.Endpoints.Results;

public class CheckSessionResultTests
{
    private CheckSessionResult _subject;

    private IdentityServerOptions _options = new IdentityServerOptions();

    private DefaultHttpContext _context = new DefaultHttpContext();

    public CheckSessionResultTests()
    {
        _context.SetIdentityServerOrigin("https://server");
        _context.SetIdentityServerBasePath("/");
        _context.Response.Body = new MemoryStream();

        _options.Authentication.CheckSessionCookieName = "foobar";

        _subject = new CheckSessionResult(_options);
    }

    [Fact]
    public async Task should_pass_results_in_body()
    {
        await _subject.ExecuteAsync(_context);

        _context.Response.StatusCode.Should().Be(200);
        _context.Response.ContentType.Should().StartWith("text/html");
        _context.Response.Headers["Content-Security-Policy"].First().Should().Contain("default-src 'none';");
        _context.Response.Headers["Content-Security-Policy"].First().Should().Contain("script-src 'sha256-fa5rxHhZ799izGRP38+h4ud5QXNT0SFaFlh4eqDumBI='");
        _context.Response.Headers["X-Content-Security-Policy"].First().Should().Contain("default-src 'none';");
        _context.Response.Headers["X-Content-Security-Policy"].First().Should().Contain("script-src 'sha256-fa5rxHhZ799izGRP38+h4ud5QXNT0SFaFlh4eqDumBI='");
        _context.Response.Body.Seek(0, SeekOrigin.Begin);
        using (var rdr = new StreamReader(_context.Response.Body))
        {
            var html = rdr.ReadToEnd();
            html.Should().Contain("<script id='cookie-name' type='application/json'>foobar</script>");
        }
    }

    [Fact]
    public async Task form_post_mode_should_add_unsafe_inline_for_csp_level_1()
    {
        _options.Csp.Level = CspLevel.One;

        await _subject.ExecuteAsync(_context);

        _context.Response.Headers["Content-Security-Policy"].First().Should().Contain("script-src 'unsafe-inline' 'sha256-fa5rxHhZ799izGRP38+h4ud5QXNT0SFaFlh4eqDumBI='");
        _context.Response.Headers["X-Content-Security-Policy"].First().Should().Contain("script-src 'unsafe-inline' 'sha256-fa5rxHhZ799izGRP38+h4ud5QXNT0SFaFlh4eqDumBI='");
    }

    [Fact]
    public async Task form_post_mode_should_not_add_deprecated_header_when_it_is_disabled()
    {
        _options.Csp.AddDeprecatedHeader = false;

        await _subject.ExecuteAsync(_context);

        _context.Response.Headers["Content-Security-Policy"].First().Should().Contain("script-src 'sha256-fa5rxHhZ799izGRP38+h4ud5QXNT0SFaFlh4eqDumBI='");
        _context.Response.Headers["X-Content-Security-Policy"].Should().BeEmpty();
    }

    [Theory]
    [InlineData("foobar")]
    [InlineData("morefoobar")]

    public async Task can_change_cached_cookiename(string cookieName)
    {
        _options.Authentication.CheckSessionCookieName = cookieName;
        await _subject.ExecuteAsync(_context);
        _context.Response.Body.Seek(0, SeekOrigin.Begin);
        using (var rdr = new StreamReader(_context.Response.Body))
        {
            var html = rdr.ReadToEnd();
            html.Should().Contain($"<script id='cookie-name' type='application/json'>{cookieName}</script>");
        }
    }

    [Fact]
    public async Task concurrent_requests_with_different_cookienames_should_each_get_their_own()
    {
        var mismatches = new ConcurrentBag<string>();

        await Parallel.ForEachAsync(Enumerable.Range(0, 2000), async (i, _) =>
        {
            var options = new IdentityServerOptions();

            options.Authentication.CheckSessionCookieName = $"tenant{i % 4}.session";

            var html = await RenderAsync(options);

            if (!html.Contains($">{options.Authentication.CheckSessionCookieName}</script>"))
            {
                mismatches.Add(options.Authentication.CheckSessionCookieName);
            }
        });

        mismatches.Should().BeEmpty();

        return;

        static async Task<string> RenderAsync(IdentityServerOptions options)
        {
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();

            await new CheckSessionResult(options).ExecuteAsync(context);

            context.Response.Body.Seek(0, SeekOrigin.Begin);
            using var reader = new StreamReader(context.Response.Body);

            return await reader.ReadToEndAsync();
        }
    }
}