using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;

namespace SimuladorMegaHair.Infrastructure.Services;

public static class FotoPrivada
{
    public static byte[]? Preparar(byte[] bytes)
    {
        try
        {
            var info=Image.Identify(bytes);
            if(info.Width>8192 || info.Height>8192 || (long)info.Width*info.Height>16000000 ||
                info.FrameMetadataCollection.Count>1) return null;
            using var imagem=Image.Load(new DecoderOptions { MaxFrames=1 },bytes);
            imagem.Mutate(x=>x.AutoOrient());
            using var saida=new MemoryStream();
            imagem.SaveAsPng(saida,new PngEncoder { SkipMetadata=true, CompressionLevel=PngCompressionLevel.Level1 });
            return saida.ToArray();
        }
        catch(Exception e) when(e is UnknownImageFormatException or InvalidImageContentException or
            NotSupportedException or ArgumentException or InvalidDataException) { return null; }
    }
}
