using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Mira.Desktop.Audio;

namespace Mira.Desktop.Transcription;

internal static class ChromeSpeech
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly byte[] StopMessage = """{"type":"stop"}"""u8.ToArray();

    public static async Task RunAsync(ChannelReader<AudioChunk> audio, string language, Action ready, Action<CaptionUpdate> update,
        CancellationToken cancellation)
    {
        var chrome = FindBrowser();
        var safeLang = SpeechSettings.SupportedLanguages.Contains(language, StringComparer.OrdinalIgnoreCase) ? language : "ar-EG";
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var bridgeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var app = builder.Build();
        app.UseWebSockets();
        app.MapGet("/", (HttpContext context) =>
        {
            if (!IsLocalHost(context)) return Results.BadRequest();
            SetResponseHeaders(context);
            context.Response.Headers["Content-Security-Policy"] =
                $"default-src 'none'; script-src 'self'; connect-src ws://127.0.0.1:{context.Connection.LocalPort}; base-uri 'none'; frame-ancestors 'none'";
            return Results.Text($"""
                <!DOCTYPE html><html lang="{safeLang}"><meta charset="utf-8"><meta name="mira-lang" content="{safeLang}"><title>ميرا</title>
                <script src="/recognize.js" defer></script></html>
                """, "text/html; charset=utf-8");
        });
        app.MapGet("/recognize.js", (HttpContext context) =>
        {
            if (!IsLocalHost(context)) return (IResult)Results.BadRequest();
            SetResponseHeaders(context);
            var script = typeof(ChromeSpeech).Assembly.GetManifestResourceStream("Mira.ChromeSpeech.js")!;
            return Results.Stream(script, "text/javascript; charset=utf-8");
        });

        int connected = 0;
        app.MapGet("/audio/{key}", async (HttpContext context, string key) =>
        {
            if (!IsLocalHost(context) || key != token || !context.WebSockets.IsWebSocketRequest ||
                context.Request.Headers.Origin != $"http://127.0.0.1:{context.Connection.LocalPort}" ||
                Interlocked.Exchange(ref connected, 1) != 0)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            using var disconnect = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, bridgeCancellation.Token);
            try
            {
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                var read = ReadAsync(socket, started, update, disconnect.Token);
                var write = SendAsync(socket, audio, started.Task, disconnect.Token);
                try
                {
                    if (await Task.WhenAny(read, write) == write) await write;
                    await read;
                }
                finally
                {
                    disconnect.Cancel();
                    try { await Task.WhenAll(read, write); } catch (Exception) { /* Preserve the first failure. */ }
                }
                finished.TrySetResult();
            }
            catch (Exception error) { finished.TrySetException(error); }
        });

        await app.StartAsync(cancellation);
        var profile = Directory.CreateTempSubdirectory("Mira-Chrome-");
        try
        {
            using var browser = Start(chrome, profile.FullName, app.Urls.Single() + "/#" + token);
            var exited = browser.WaitForExitAsync(bridgeCancellation.Token);
            try
            {
                var first = await Task.WhenAny(started.Task, finished.Task, exited)
                    .WaitAsync(TimeSpan.FromSeconds(15), cancellation);
                if (first == finished.Task) await finished.Task;
                if (first != started.Task) throw new InvalidOperationException("Chrome ما فتحش خدمة الكتابة.");
                ready();

                if (await Task.WhenAny(finished.Task, exited).WaitAsync(cancellation) == exited)
                    throw new InvalidOperationException("Chrome اتقفل أثناء الكتابة. ابدئي الجلسة تاني.");
                await finished.Task;
            }
            finally
            {
                bridgeCancellation.Cancel();
                await StopBrowserAsync(browser);
                if (finished.Task.IsFaulted) _ = finished.Task.Exception;
            }
        }
        catch (WebSocketException error)
        {
            throw new InvalidOperationException("الاتصال بين ميرا وChrome وقف. ابدئي الجلسة تاني.", error);
        }
        catch (TimeoutException error)
        {
            throw new InvalidOperationException("Chrome ما بدأش الكتابة. اتأكدي إن الإنترنت شغّال وجرّبي تاني.", error);
        }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException("ويندوز ما قدرش يفتح Chrome للكتابة.", error);
        }
        finally
        {
            bridgeCancellation.Cancel();
            await app.StopAsync();
            try { profile.Delete(recursive: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool IsLocalHost(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } client && IPAddress.IsLoopback(client) &&
        context.Request.Host.Host == "127.0.0.1" && context.Request.Host.Port == context.Connection.LocalPort;

    private static void SetResponseHeaders(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    }

    private static async Task SendAsync(WebSocket socket, ChannelReader<AudioChunk> audio, Task started,
        CancellationToken cancellation)
    {
        await started.WaitAsync(cancellation);
        await foreach (var chunk in audio.ReadAllAsync(cancellation))
        {
            var pcm = CloudPcm.Encode(chunk);
            if (pcm.Length != 0) await socket.SendAsync(pcm.AsMemory(), WebSocketMessageType.Binary, true, cancellation);
        }
        await socket.SendAsync(StopMessage.AsMemory(), WebSocketMessageType.Text, true, cancellation);
    }

    private static async Task ReadAsync(WebSocket socket, TaskCompletionSource started, Action<CaptionUpdate> update,
        CancellationToken cancellation)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(), cancellation);
            if (part.MessageType != WebSocketMessageType.Text || message.Length + part.Count > 65536)
                throw new InvalidOperationException("الاتصال بين ميرا وChrome وقف أثناء الكتابة.");
            message.Write(buffer.AsSpan(0, part.Count));
            if (!part.EndOfMessage) continue;
            var item = JsonSerializer.Deserialize<BrowserMessage>(message.GetBuffer().AsSpan(0, (int)message.Length), Json);
            message.SetLength(0);
            switch (item?.Type)
            {
                case "ready": started.TrySetResult(); break;
                case "done": return;
                case "caption":
                    var offset = TimeSpan.FromMilliseconds(Math.Clamp(item.Elapsed, 0, int.MaxValue));
                    var lines = (item.Lines ?? []).Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(text => new CaptionLine(text, offset)).ToArray();
                    update(new CaptionUpdate(lines, item.Draft ?? ""));
                    break;
                case "error": throw new InvalidOperationException(item.Code switch
                {
                    "network" => "جوجل ما ردتش من Chrome. اتأكدي إن الإنترنت شغّال وجرّبي تاني.",
                    "unsupported" or "language-not-supported" => "Chrome ما قدرش يشغّل كتابة العربي. حدّثي Chrome وجرّبي تاني.",
                    "not-allowed" or "service-not-allowed" => "Chrome منع خدمة الكتابة. اتأكدي إن سياسة المتصفح سامحة بالتعرّف على الكلام.",
                    _ => "خدمة الكتابة في Chrome وقفت. ابدئي الجلسة تاني.",
                });
            }
        }
    }

    private static string FindBrowser()
    {
        string?[] paths =
        [
            ReadAppPath(@"Software\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe"),
            ReadAppPath(@"Software\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
        ];
        foreach (string? candidate in paths)
        {
            string? path = candidate?.Trim('"');
            if (path is not null && File.Exists(path) && FileVersionInfo.GetVersionInfo(path).FileMajorPart >= 135)
                return path;
        }
        throw new InvalidOperationException("اختيار جوجل محتاج Chrome أو Edge إصدار 135 أو أحدث. ثبّتيه أو حدّثيه وجرّبي تاني.");
    }

    private static string? ReadAppPath(string subKey)
    {
        using var current = Registry.CurrentUser.OpenSubKey(subKey);
        if (current?.GetValue(null) is string userPath && userPath.Length > 0) return userPath;
        using var machine = Registry.LocalMachine.OpenSubKey(subKey);
        return machine?.GetValue(null) as string;
    }

    private static Process Start(string chrome, string profile, string url)
    {
        var info = new ProcessStartInfo(chrome) { UseShellExecute = false, CreateNoWindow = true };
        string[] arguments =
        [
            "--headless=new", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-sync",
            "--autoplay-policy=no-user-gesture-required", "--user-data-dir=" + profile, url,
        ];
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new InvalidOperationException("ميرا ما قدرتش تشغّل Chrome.");
    }

    private static async Task StopBrowserAsync(Process browser)
    {
        try
        {
            if (!browser.HasExited) browser.Kill(entireProcessTree: true);
            await browser.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or TimeoutException) { }
    }

    private sealed record BrowserMessage(string? Type, string? Code, string[]? Lines, string? Draft, double Elapsed);
}
