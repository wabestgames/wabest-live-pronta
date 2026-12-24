using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json.Nodes;
using LivePronta.App;
using LivePronta.Core;

namespace LivePronta.App.Tests;

public sealed class PackOverlaysTests : IDisposable
{
    private readonly string _obs = Path.Combine(Path.GetTempPath(), "wabest-teste-pack-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_obs, true); } catch { } }

    [Fact]
    public void Cria_as_imagens_que_as_cenas_usam_e_respeita_a_arte_da_pessoa()
    {
        PackOverlays.Criar(_obs);
        var arq = GeradorCenasObs.Gerar(_obs, 1920, 1080, AudioCenas.PadraoDoWindows);
        var usadas = JsonNode.Parse(File.ReadAllText(arq))!["sources"]!.AsArray().Where(f => (string?)f!["id"] == "image_source").Select(f => (string)f!["settings"]!["file"]!).ToList();
        Assert.Equal(5, usadas.Count);
        Assert.All(GeradorCenasObs.Imagens, n => Assert.True(File.Exists(Path.Combine(GeradorCenasObs.PastaImagens(_obs), n)), n));
        Assert.All(usadas, f => Assert.True(File.Exists(f), f));

        // a moldura precisa ser transparente no meio, senão tapa a câmera
        using (var m = new Bitmap(usadas.Single(f => f.EndsWith("moldura-camera-centro.png")))) Assert.Equal(0, m.GetPixel(m.Width / 2, m.Height / 2).A);

        File.WriteAllText(usadas[0], "arte da pessoa");
        PackOverlays.Criar(_obs);
        Assert.Equal("arte da pessoa", File.ReadAllText(usadas[0]));
    }

    [Fact]
    public void Previa_de_todas_as_cenas()
    {
        var pasta = Environment.GetEnvironmentVariable("WABEST_CAPTURAS");
        if (pasta is not null) Directory.CreateDirectory(pasta);
        foreach (var cena in GeradorCenasObs.Cenas)
        {
            using var b = PackOverlays.Previa(cena, 1280);
            Assert.True(b.GetPixel(0, 360).GetBrightness() < 0.5, "borda clara em " + cena);
            Assert.Equal(720, b.Height);
            if (pasta is not null) b.Save(Path.Combine(pasta, $"cena-{Array.IndexOf(GeradorCenasObs.Cenas, cena) + 1}.png"), ImageFormat.Png);
        }
    }
}
