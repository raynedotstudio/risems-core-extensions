using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Rise.Extensibility;

[assembly: RiseExtension(typeof(Rise.Lyrics.LyricsExtension))]

namespace Rise.Lyrics;

// Lyrics requests the player can make. Each takes and returns JSON, so the player holds no lyrics types.
public sealed class LyricsExtension : IRiseExtension
{
    private LyricsView? view;
    private Microsoft.UI.Dispatching.DispatcherQueue? ui;
    private LyricsStateDto? lastState;
    private long position;
    private int activeIndex = -1;
    private readonly LyricsLoader loader = new();
    private LyricsSettings settings = new();

    public void Initialize(IExtensionHost host)
    {
        settings = LyricsSettings.Load(host.DataFolder);

        host.Handle("lyrics.settings.get", _ => Task.FromResult<JsonElement?>(WriteSettings()));

        // The host owns the settings controls and sends each change here, so the extension stays the single store.
        host.Handle("lyrics.settings.set", payload =>
        {
            if (payload is not { } p) return Task.FromResult<JsonElement?>(WriteSettings());
            if (p.TryGetProperty("internetFallback", out var a)) settings.InternetFallback = a.GetBoolean();
            if (p.TryGetProperty("unison", out var b)) settings.Unison = b.GetBoolean();
            if (p.TryGetProperty("lrclib", out var d)) settings.Lrclib = d.GetBoolean();
            if (p.TryGetProperty("embed", out var e)) settings.Embed = e.GetBoolean();
            settings.Save();
            return Task.FromResult<JsonElement?>(WriteSettings());
        });

        // Runs off the UI thread, so the view is refreshed by the player when it next opens, not here.
        host.Handle("lyrics.settings.reset", _ =>
        {
            settings.ResetToDefaults();
            settings.Save();
            return Task.FromResult<JsonElement?>(WriteSettings());
        });

        // The view is a WinUI element, so it is created on the first panel open, which the player raises on the UI thread.
        host.Subscribe("player.lyricsVisible", payload =>
        {
            var open = payload is { } p && p.TryGetProperty("open", out var o) && o.GetBoolean();
            if (view == null && open)
            {
                // The panel is created on the UI thread, so its dispatcher is captured here for background loads.
                ui = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
                view = new LyricsView(ms => host.Raise("player.seek", JsonSerializer.SerializeToElement(new { positionMs = ms })), () => position);
                host.AttachView("player.lyricsPanel", view);
                if (lastState is { } state) view.ApplyState(state);
                view.ApplyActive(activeIndex);
            }
            view?.SetActive(open);
        });

        host.Subscribe("player.lyricsPosition", payload =>
        {
            if (payload is not { } p || !p.TryGetProperty("positionMs", out var ms)) return;
            position = ms.GetInt64();
            var index = loader.ActiveIndex(position);
            if (index == activeIndex) return;
            activeIndex = index;
            ui?.TryEnqueue(() => view?.ApplyActive(index));
        });

        host.Handle("lyrics.load", async payload =>
        {
            var request = new LoadRequest(
                Path: ReadString(payload, "path"),
                Title: ReadString(payload, "title"),
                Artist: ReadString(payload, "artist"),
                Album: ReadString(payload, "album"),
                InternetFallback: settings.InternetFallback,
                Unison: settings.Unison,
                Lrclib: settings.Lrclib,
                Embed: settings.Embed);
            var state = await loader.LoadAsync(request);
            lastState = state;
            activeIndex = loader.ActiveIndex(position);
            var index = activeIndex;
            ui?.TryEnqueue(() =>
            {
                view?.ApplyState(state);
                view?.ApplyActive(index);
            });
            return JsonSerializer.SerializeToElement(new { plainText = loader.PlainText, lineCount = state.DisplayLines.Count }, Wire);
        });

        host.Handle("lyrics.plainText", payload => Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { text = loader.PlainText }, Wire)));

        host.Handle("lyrics.parse", payload =>
            Task.FromResult<JsonElement?>(WriteLines(LrcParser.Parse(ReadString(payload, "text")))));
    }

    private JsonElement WriteSettings() => JsonSerializer.SerializeToElement(new
    {
        internetFallback = settings.InternetFallback,
        unison = settings.Unison,
        lrclib = settings.Lrclib,
        embed = settings.Embed,
    }, Wire);

    private static JsonElement WriteLines(IReadOnlyList<LyricLine> lines) =>
        JsonSerializer.SerializeToElement(LyricsWire.ToDto(lines), Wire);

    private static string ReadString(JsonElement? payload, string name) =>
        payload is { } p && p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
}
