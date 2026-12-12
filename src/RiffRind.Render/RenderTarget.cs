using Silk.NET.OpenGL;

namespace RiffRind.Render;

/// <summary>
/// An off-screen multisampled framebuffer (color + depth) resolved into a texture, e.g. a view drawn as an
/// image inside a screen. Resizes lazily.
/// </summary>
public sealed class RenderTarget : IDisposable
{
    private readonly GL _gl;
    private readonly int _samples;
    private uint _msFbo, _msColor, _msDepth, _fbo, _texture;
    // The graphics card's own time for what is drawn into the target (GpuTime): two queries taken in turn, each read
    // a frame later, when its result is there without waiting for it.
    private readonly uint[] _queries = new uint[2];
    private int _query;
    private bool _timing;

    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>The resolved image, bottom row first. It changes when the target is resized.</summary>
    public TextureHandle Texture => new(_texture);

    public RenderTarget(Renderer renderer, int samples = 4)
    {
        _gl = renderer.Gl;
        _gl.GetInteger((GLEnum)0x8D57, out var max); // GL_MAX_SAMPLES
        _samples = Math.Clamp(samples, 1, Math.Max(1, max));
    }

    /// <summary>
    /// Makes the target <paramref name="width"/>×<paramref name="height"/> pixels and starts drawing into all of
    /// it, cleared to <paramref name="clear"/> (colour and depth).
    /// </summary>
    public void Begin(int width, int height, System.Numerics.Vector3 clear)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width != Width || height != Height) Create(width, height);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msFbo);
        _gl.Viewport(0, 0, (uint)width, (uint)height);
        _gl.ClearColor(clear.X, clear.Y, clear.Z, 1);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        if (!GpuTime.Measure) return;
        if (_queries[0] == 0) (_queries[0], _queries[1]) = (_gl.GenQuery(), _gl.GenQuery());
        _gl.BeginQuery(QueryTarget.TimeElapsed, _queries[_query]);
        _timing = true;
    }

    /// <summary>Resolves the samples into <see cref="Texture"/> and binds the window's framebuffer again.</summary>
    public void End()
    {
        _gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _msFbo);
        _gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, _fbo);
        _gl.BlitFramebuffer(0, 0, Width, Height, 0, 0, Width, Height, ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        if (!_timing) return;
        _timing = false;
        _gl.EndQuery(QueryTarget.TimeElapsed);
        _query ^= 1;
        // (The other query is last frame's: done by now, or it is left for the next frame.)
        _gl.GetQueryObject(_queries[_query], QueryObjectParameterName.ResultAvailable, out int ready);
        if (ready == 0) return;
        _gl.GetQueryObject(_queries[_query], QueryObjectParameterName.Result, out ulong nanoseconds);
        GpuTime.Add(nanoseconds / 1e6);
    }

    /// <summary>Waits for everything drawn so far and returns how long the last <see cref="Begin"/> to <see cref="End"/>
    /// took the graphics card, in milliseconds (tools: this stalls the frame); 0 when <see cref="GpuTime.Measure"/> is off.</summary>
    public double LastGpuMs()
    {
        if (_queries[0] == 0) return 0;
        _gl.GetQueryObject(_queries[_query ^ 1], QueryObjectParameterName.Result, out ulong nanoseconds); // waits
        return nanoseconds / 1e6;
    }

    private void Create(int width, int height)
    {
        Release();
        Width = width;
        Height = height;
        _msFbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _msFbo);
        _msColor = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _msColor);
        _gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, (uint)_samples, InternalFormat.Rgba8, (uint)width, (uint)height);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, RenderbufferTarget.Renderbuffer, _msColor);
        _msDepth = _gl.GenRenderbuffer();
        _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _msDepth);
        _gl.RenderbufferStorageMultisample(RenderbufferTarget.Renderbuffer, (uint)_samples, InternalFormat.DepthComponent24, (uint)width, (uint)height);
        _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, _msDepth);

        _texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)width, (uint)height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, ReadOnlySpan<byte>.Empty); // storage only
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        _fbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, _texture, 0);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }

    private void Release()
    {
        if (_msFbo == 0) return;
        _gl.DeleteFramebuffer(_msFbo);
        _gl.DeleteRenderbuffer(_msColor);
        _gl.DeleteRenderbuffer(_msDepth);
        _gl.DeleteFramebuffer(_fbo);
        _gl.DeleteTexture(_texture);
        _msFbo = _fbo = _texture = 0;
    }

    /// <summary>Reads the resolved texture as RGB rows, top row first (screenshots, tests).</summary>
    public byte[] ReadPixels()
    {
        var pixels = new byte[Width * Height * 3];
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        _gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
        _gl.ReadPixels<byte>(0, 0, (uint)Width, (uint)Height, PixelFormat.Rgb, PixelType.UnsignedByte, pixels);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        var flipped = new byte[pixels.Length];
        var row = Width * 3;
        for (var y = 0; y < Height; y++) System.Buffer.BlockCopy(pixels, (Height - 1 - y) * row, flipped, y * row, row);
        return flipped;
    }

    public void Dispose()
    {
        Release();
        if (_queries[0] == 0) return;
        _gl.DeleteQuery(_queries[0]);
        _gl.DeleteQuery(_queries[1]);
        _queries[0] = _queries[1] = 0;
    }
}

/// <summary>
/// How long the graphics card itself takes to draw the render targets (the views' pictures): the time a frame's draw
/// calls take on the CPU says nothing of it. Off unless <see cref="Measure"/> is set (RIFFRIND_FRAME_STATS, tools).
/// </summary>
public static class GpuTime
{
    public static bool Measure { get; set; }
    private static double _sum, _max;
    private static int _count;

    internal static void Add(double ms)
    {
        _sum += ms;
        _max = Math.Max(_max, ms);
        _count++;
    }

    /// <summary>The targets drawn since the last call: how many, their average and their longest time (ms).</summary>
    public static (int Targets, double Average, double Max) Take()
    {
        var taken = (_count, _count > 0 ? _sum / _count : 0, _max);
        (_sum, _max, _count) = (0, 0, 0);
        return taken;
    }
}
