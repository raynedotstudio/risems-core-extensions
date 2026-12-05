using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Rise.Visualiser;

// Entry point for the visualiser extension. The host loads this type through IVisualiserRenderer.
public sealed class VisualiserRenderer : IVisualiserRenderer
{
    private readonly ClassicVisualiser classic = new();

    public int OutputWidth => ClassicVisualiser.Width;
    public int OutputHeight => ClassicVisualiser.Height;

    public bool UsesFrequencyData(string effectId) => ClassicVisualiser.UsesFrequencyData(effectId);

    public ReadOnlySpan<byte> Draw(string effectId, ReadOnlySpan<byte> frequencyImage, int width, int height, int stride) =>
        classic.Draw(effectId, frequencyImage, width, height, stride);

    public void SetTransparentBackground(bool transparent) => classic.TransparentBackground = transparent;

    public void SetUseAlbumArtColors(bool useAlbumArtColors) => classic.UseAlbumArtColors = useAlbumArtColors;

    public void SetPalette((byte R, byte G, byte B)[]? palette) => classic.AlbumArtPalette = palette;

    public void SetPaletteFromSource(string source, IReadOnlyList<string> customColours) =>
        classic.AlbumArtPalette = VisualiserPalette.BuildFromSource(source, customColours);

    public async Task SetPaletteFromAlbumArtAsync(byte[]? albumArt) =>
        classic.AlbumArtPalette = await VisualiserPalette.ExtractFromAlbumArtAsync(albumArt);

    public void SetCustomPreset(string? path) => classic.SetCustomPreset(path);
}
