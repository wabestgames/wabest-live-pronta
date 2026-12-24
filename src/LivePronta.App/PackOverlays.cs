using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text.Json.Nodes;
using LivePronta.Core;

namespace LivePronta.App;

/// <summary>
/// O pack de overlays padrão. As imagens são desenhadas pelo próprio programa (1920x1080, sem arquivos de terceiros
/// e sem marca de canal nenhum). Os títulos NÃO ficam na imagem: são textos do OBS, que a pessoa edita com dois cliques.
/// </summary>
internal static class PackOverlays
{
    private static readonly Color Escuro = Color.FromArgb(2, 13, 28), Marinho = Color.FromArgb(5, 40, 78),
        Azul = Color.FromArgb(24, 104, 190), Amarelo = Color.FromArgb(248, 208, 72);

    /// <summary>Cria as imagens que faltam. Uma imagem que já existe não é trocada: a pessoa pode ter posto a arte dela.</summary>
    public static string Criar(string pastaObs)
    {
        var pasta = GeradorCenasObs.PastaImagens(pastaObs);
        Directory.CreateDirectory(pasta);
        foreach (var nome in GeradorCenasObs.Imagens)
        {
            var arq = Path.Combine(pasta, nome);
            if (File.Exists(arq)) continue;
            using var b = Desenhar(nome);
            b.Save(arq, ImageFormat.Png);
        }
        return pasta;
    }

    internal static Bitmap Desenhar(string nome)
    {
        if (nome is GeradorCenasObs.ImgMolduraCentro or GeradorCenasObs.ImgMolduraCanto)
        {
            var c = GeradorCenasObs.CameraJogo(nome == GeradorCenasObs.ImgMolduraCanto ? PosicaoCamera.CantoEsquerdo : PosicaoCamera.CentroDeBaixo); const int m = GeradorCenasObs.MargemMoldura;
            var mold = new Bitmap(c.Width + 2 * m, c.Height + 2 * m, PixelFormat.Format32bppArgb);
            using var gm = Tela(mold);
            Moldura(gm, new Rectangle(m, m, c.Width, c.Height));
            return mold;
        }
        var b = new Bitmap(1920, 1080, PixelFormat.Format32bppArgb);
        using var g = Tela(b);
        Fundo(g);
        if (nome == GeradorCenasObs.ImgPapo)
        {
            var cam = GeradorCenasObs.CameraPapo; var chat = GeradorCenasObs.PainelChat; var faixa = GeradorCenasObs.FaixaPapo;
            using (var vazio = new SolidBrush(Color.FromArgb(255, 3, 20, 40))) g.FillRectangle(vazio, cam);
            Moldura(g, cam);
            using (var painel = new SolidBrush(Color.FromArgb(215, 3, 20, 40)))
            {
                g.FillRectangle(painel, chat);
                g.FillRectangle(painel, faixa);
            }
            using var borda = new Pen(Azul, 3); g.DrawRectangle(borda, chat);
            using var am = new SolidBrush(Amarelo);
            g.FillRectangle(am, chat.X, chat.Y, chat.Width, 60);
            g.FillRectangle(am, faixa.X, faixa.Y, 10, faixa.Height);
            using var f = new Font("Segoe UI", 34, FontStyle.Bold, GraphicsUnit.Pixel); using var esc = new SolidBrush(Escuro);
            g.DrawString("CHAT", f, esc, new RectangleF(chat.X, chat.Y, chat.Width, 60), Centro);
        }
        else Simbolo(g, nome);
        return b;
    }

    private static readonly StringFormat Centro = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    private static Graphics Tela(Bitmap b)
    {
        b.SetResolution(96, 96);
        var g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }

    private static void Fundo(Graphics g)
    {
        g.Clear(Marinho);
        using (var d = new LinearGradientBrush(new Rectangle(0, 0, 1920, 1080), Marinho, Escuro, 55f)) g.FillRectangle(d, 0, 0, 1920, 1080);
        // faixas diagonais nos cantos
        void Faixa(int x, int largura, Color cor, bool emCima)
        {
            using var br = new SolidBrush(cor);
            g.FillPolygon(br, emCima
                ? [new Point(x, 0), new Point(x + largura, 0), new Point(x + largura - 420, 420), new Point(x - 420, 420)]
                : new Point[] { new(x, 1080), new(x + largura, 1080), new(x + largura + 420, 660), new(x + 420, 660) });
        }
        var clip = g.Save();
        using (var canto = new GraphicsPath())
        {
            canto.AddPolygon([new Point(0, 0), new Point(420, 0), new Point(0, 420)]);
            canto.AddPolygon([new Point(1920, 1080), new Point(1500, 1080), new Point(1920, 660)]);
            g.SetClip(canto);
            Faixa(330, 60, Color.FromArgb(150, Azul), true); Faixa(235, 40, Amarelo, true); Faixa(60, 120, Color.FromArgb(70, Azul), true);
            g.TranslateTransform(1920, 1080); g.RotateTransform(180);
            Faixa(330, 60, Color.FromArgb(150, Azul), true); Faixa(235, 40, Amarelo, true); Faixa(60, 120, Color.FromArgb(70, Azul), true);
        }
        g.Restore(clip);
        // malha de pontos discreta
        using var ponto = new SolidBrush(Color.FromArgb(26, 255, 255, 255));
        for (var x = 1540; x < 1860; x += 32) for (var y = 60; y < 250; y += 32) g.FillEllipse(ponto, x, y, 6, 6);
        for (var x = 60; x < 380; x += 32) for (var y = 850; y < 1040; y += 32) g.FillEllipse(ponto, x, y, 6, 6);
    }

    private static void Moldura(Graphics g, Rectangle r)
    {
        using var fora = new Pen(Azul, 6); g.DrawRectangle(fora, r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6);
        // cantos amarelos
        var t = Math.Max(28, r.Width / 10); const int e = 7;
        using var p = new Pen(Amarelo, 8) { LineJoin = LineJoin.Miter };
        int x0 = r.X - e + 3, y0 = r.Y - e + 3, x1 = r.Right + e - 3, y1 = r.Bottom + e - 3;
        g.DrawLines(p, [new Point(x0, y0 + t), new Point(x0, y0), new Point(x0 + t, y0)]);
        g.DrawLines(p, [new Point(x1 - t, y1), new Point(x1, y1), new Point(x1, y1 - t)]);
    }

    private static void Simbolo(Graphics g, string nome)
    {
        const int cx = 960, cy = 320, r = 120;
        using var anel = new Pen(Azul, 10); g.DrawEllipse(anel, cx - r, cy - r, 2 * r, 2 * r);
        using var arco = new Pen(Amarelo, 10) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(arco, cx - r, cy - r, 2 * r, 2 * r, -90, 110);
        using var br = new SolidBrush(Color.White);
        if (nome == GeradorCenasObs.ImgInicio) g.FillPolygon(br, [new Point(cx - 34, cy - 58), new Point(cx + 62, cy), new Point(cx - 34, cy + 58)]);
        else if (nome == GeradorCenasObs.ImgPausa) { g.FillRectangle(br, cx - 44, cy - 54, 30, 108); g.FillRectangle(br, cx + 14, cy - 54, 30, 108); }
        else
        {
            using var v = new Pen(Color.White, 20) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(v, [new Point(cx - 50, cy + 4), new Point(cx - 14, cy + 40), new Point(cx + 54, cy - 38)]);
        }
        using var linha = new SolidBrush(Amarelo); g.FillRectangle(linha, cx - 90, 690, 180, 8);
    }

    // ================= prévia =================
    private static readonly Dictionary<(string, PosicaoCamera), Bitmap> _previas = [];

    /// <summary>Miniatura guardada na memória (só a cena Gameplay muda com a posição da câmera).</summary>
    public static Bitmap Miniatura(string cena, PosicaoCamera p)
    {
        if (cena != GeradorCenasObs.Cenas[2]) p = default;
        return _previas.TryGetValue((cena, p), out var b) ? b : _previas[(cena, p)] = Previa(cena, 480, p);
    }

    /// <summary>Monta a cena a partir da MESMA coleção que vai para o OBS, com exemplos no lugar da câmera, do jogo e do chat.</summary>
    internal static Bitmap Previa(string cena, int largura, PosicaoCamera posicao = PosicaoCamera.CentroDeBaixo)
    {
        var fontes = GeradorCenasObs.Colecao(1920, 1080, AudioCenas.PadraoDoWindows, "previa", posicao)["sources"]!.AsArray();
        using var b = new Bitmap(1920, 1080, PixelFormat.Format32bppArgb);
        using (var g = Tela(b))
        {
            g.Clear(Color.Black);
            var itens = fontes.Single(f => (string?)f!["id"] == "scene" && (string?)f["name"] == cena)!["settings"]!["items"]!.AsArray();
            foreach (var i in itens.Where(i => (bool)i!["visible"]!))
            {
                var fonte = fontes.Single(f => (string?)f!["uuid"] == (string?)i!["source_uuid"])!;
                var area = new RectangleF((float)(double)i!["pos"]!["x"]!, (float)(double)i["pos"]!["y"]!, (float)(double)i["bounds"]!["x"]!, (float)(double)i["bounds"]!["y"]!);
                Exemplo(g, fonte, area);
            }
        }
        var saida = new Bitmap(largura, largura * 9 / 16); using var s = Tela(saida);
        using var bordas = new ImageAttributes(); bordas.SetWrapMode(WrapMode.TileFlipXY);   // sem isto a redução clareia a borda
        s.DrawImage(b, new Rectangle(0, 0, saida.Width, saida.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, bordas);
        return saida;
    }

    private static void Exemplo(Graphics g, JsonNode fonte, RectangleF area)
    {
        using var f = new Font("Segoe UI", 100, FontStyle.Bold, GraphicsUnit.Pixel);
        void Escrever(string t, RectangleF onde, Color cor)
        {
            var m = g.MeasureString(t, f); var k = Math.Min(onde.Width / m.Width, onde.Height / m.Height);
            using var ajustada = new Font("Segoe UI", 100 * k, FontStyle.Bold, GraphicsUnit.Pixel); using var br = new SolidBrush(cor);
            g.DrawString(t, ajustada, br, onde, new StringFormat(Centro) { FormatFlags = StringFormatFlags.NoWrap });
        }
        switch ((string?)fonte["id"])
        {
            case "image_source":
                using (var img = Desenhar(Path.GetFileName((string)fonte["settings"]!["file"]!))) g.DrawImage(img, area);
                break;
            case "text_gdiplus":
                Escrever((string)fonte["settings"]!["text"]!, area, ColorTranslator.FromWin32((int)((uint)fonte["settings"]!["color"]! & 0xFFFFFF)));
                break;
            case "game_capture":
                using (var d = new LinearGradientBrush(area, Color.FromArgb(70, 92, 60), Color.FromArgb(24, 34, 44), 90f)) g.FillRectangle(d, area);
                Escrever("SEU JOGO", RectangleF.Inflate(area, -560, -420), Color.FromArgb(120, 255, 255, 255));
                break;
            case "dshow_input":
                using (var d = new LinearGradientBrush(area, Color.FromArgb(88, 110, 140), Color.FromArgb(40, 54, 78), 90f)) g.FillRectangle(d, area);
                var est = g.Save(); g.SetClip(area, CombineMode.Intersect);
                using (var p = new SolidBrush(Color.FromArgb(200, 214, 224, 238)))
                {
                    var h = area.Height; var cx = area.X + area.Width / 2;
                    g.FillEllipse(p, cx - h * .15f, area.Y + h * .2f, h * .3f, h * .34f);
                    g.FillEllipse(p, cx - h * .34f, area.Y + h * .6f, h * .68f, h * .8f);
                }
                g.Restore(est);
                break;
            case "browser_source":
                using (var n = new SolidBrush(Color.FromArgb(220, 248, 208, 72))) using (var t = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                    for (var k = 0; k < 9; k++)
                    {
                        var y = area.Y + 20 + k * 74;
                        g.FillRectangle(n, area.X + 16, y, 110 + k * 37 % 60, 18); g.FillRectangle(t, area.X + 16, y + 28, 210 + k * 83 % 190, 18);
                    }
                break;
        }
    }
}
