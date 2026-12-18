using SkiaSharp;

namespace SimuladorMegaHair.Infrastructure.Services;

// Decodifica a entrada externa antes de entregar pixels normalizados ao motor.
public static class FotoPrivada
{
    public static byte[]? Preparar(byte[] bytes)
    {
        if (bytes.Length > 10 * 1024 * 1024 ||
            !ImageFormatHelper.EhImagemValida(bytes, null, out _)) return null;
        using var stream = new MemoryStream(bytes, writable:false);
        using var codec = SKCodec.Create(stream);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
            return null;
        int w=codec.Info.Width, h=codec.Info.Height;
        if (w is <1 or >8192 || h is <1 or >8192 || (long)w*h>16000000 || codec.FrameCount>1)
            return null;
        using var pixels = new SKBitmap(new SKImageInfo(w,h,SKColorType.Rgba8888,SKAlphaType.Premul));
        if (codec.GetPixels(pixels.Info,pixels.GetPixels()) != SKCodecResult.Success) return null;
        var orientation = codec.EncodedOrigin;
        bool swap = (int)orientation >= 5;
        using var result = new SKBitmap(swap?h:w,swap?w:h,SKColorType.Rgba8888,SKAlphaType.Premul);
        using (var canvas = new SKCanvas(result))
        {
            canvas.Clear(SKColors.Transparent);
            switch (orientation)
            {
                case SKEncodedOrigin.TopRight: canvas.Translate(w,0); canvas.Scale(-1,1); break;
                case SKEncodedOrigin.BottomRight: canvas.Translate(w,h); canvas.RotateDegrees(180); break;
                case SKEncodedOrigin.BottomLeft: canvas.Translate(0,h); canvas.Scale(1,-1); break;
                case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1,-1); break;
                case SKEncodedOrigin.RightTop: canvas.Translate(h,0); canvas.RotateDegrees(90); break;
                case SKEncodedOrigin.RightBottom: canvas.Translate(h,w); canvas.RotateDegrees(90); canvas.Scale(-1,1); break;
                case SKEncodedOrigin.LeftBottom: canvas.Translate(0,w); canvas.RotateDegrees(-90); break;
            }
            canvas.DrawBitmap(pixels,0,0);
        }
        using var png = result.Encode(SKEncodedImageFormat.Png,100);
        return png?.ToArray();
    }
}
