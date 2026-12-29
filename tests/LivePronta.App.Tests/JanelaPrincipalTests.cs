using LivePronta.App;
using LivePronta.Core;

namespace LivePronta.App.Tests;

/// <summary>
/// Monta a janela com dados de exemplo, sem ler o PC nem mexer em nada.
/// Com a variável WABEST_CAPTURAS apontando para uma pasta, salva uma imagem de cada passo (para conferir o visual).
/// </summary>
public class JanelaPrincipalTests
{
    private static void EmSta(Action acao)
    {
        Exception? erro = null;
        var t = new Thread(() => { try { acao(); } catch (Exception e) { erro = e; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (erro is not null) throw new Exception(erro.Message, erro);
    }

    private static JanelaPrincipal Janela()
    {
        var d = new Diagnostico(new InfoSistema("Windows 11 Core", "26H2", 26300, true),
            new InfoProcessador("Intel(R) Core(TM) Ultra 5 125H", 14, 18), 16,
            [ClassificadorPlacaVideo.Classificar("Intel(R) Arc(TM) Graphics"), ClassificadorPlacaVideo.Classificar("NVIDIA GeForce GTX 1050 Ti")], new InfoObs(true, new Version(33, 0, 3), @"C:\obs"),
            new InfoRede(TipoConexao.WiFi, "Intel(R) Wi-Fi 6E AX211", 5, 80), 52);
        var j = new JanelaPrincipal(Path.GetTempPath()) { Diag = d, Ver = CalculadoraVeredito.Calcular(d) };
        DispositivoAudio S(string n, string i, string id) => new(TipoAudio.Saida, n, i, id);
        DispositivoAudio E(string n, string i, string id) => new(TipoAudio.Entrada, n, i, id);
        j.OpcoesAudio = ClassificadorAudio.Opcoes(
            [S("Alto-falantes", "Fuxi-H6", "a"), E("Microfone", "Fuxi-H6", "b"), S("Alto-falantes", "Realtek(R) Audio", "c"),
             E("Grupo de microfones", "Tecnologia Intel® Smart Sound para microfones digitais", "d")], "c", "d");
        j.Esc = new Escolhas
        {
            YouTube = true, Twitch = true, ChaveTwitch = "tw",
            Outra = true, NomeOutra = "Starvios", ServidorOutra = "rtmp://hls-eu1.starvios.com:1936/live", ChaveOutra = "st",
        };
        return j;
    }

    private static void Capturar(Form f, string nome)
    {
        var pasta = Environment.GetEnvironmentVariable("WABEST_CAPTURAS");
        if (string.IsNullOrEmpty(pasta)) return;
        Directory.CreateDirectory(pasta);
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(Path.Combine(pasta, nome + ".png"));
    }

    private static Button Proximo(Form f) => f.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<Button>()).Single(b => b.Text.Contains('▶') || b.Text.Contains("Configurar") || b.Text.Contains("Concluir"));

    [Fact]
    public void Os_tres_passos_montam_sem_erro_e_o_botao_segue_as_regras() => EmSta(() =>
    {
        using var j = Janela();
        j.Show(); j.Refresh();

        j.IrPara(0); Application.DoEvents(); Capturar(j, "1-diagnostico");
        Assert.True(Proximo(j).Enabled);                     // PC atende ao mínimo

        j.IrPara(1); Application.DoEvents(); Capturar(j, "2-escolhas");
        Assert.True(Proximo(j).Enabled);
        Assert.Equal(3, j.Esc.Qualidade);                    // PC forte com 52 Mbps: 1080p 60 sugerida

        j.Esc.YouTubePelaConta = false; j.Esc.ChaveYouTube = "yt"; j.IrPara(1); Application.DoEvents(); Capturar(j, "2-escolhas-chave");
        Assert.True(Proximo(j).Enabled);
        j.IrPara(3); Application.DoEvents(); Capturar(j, "4-teste-chave");
        j.Esc.YouTubePelaConta = true;

        j.Esc.ChaveTwitch = ""; j.IrPara(1); Application.DoEvents();
        Assert.False(Proximo(j).Enabled);                    // falta chave: não segue
        j.Esc.ChaveTwitch = "tw";

        j.TemPlugin = _ => false;
        j.IrPara(2); Application.DoEvents(); Capturar(j, "3-resumo-sem-plugin");
        j.TemPlugin = _ => true;
        j.IrPara(2); Application.DoEvents(); Capturar(j, "3-resumo");
        j.Esc.CameraNoJogo = PosicaoCamera.CantoEsquerdo; j.IrPara(2); Application.DoEvents(); Capturar(j, "3-resumo-canto");
        Assert.Contains("Configurar", Proximo(j).Text);

        j.IrPara(3); Application.DoEvents(); Capturar(j, "4-teste-antes");
        Assert.Contains("Concluir", Proximo(j).Text);

        // live real de 20/12 que travou: reprovado, com botão para descer a qualidade
        string[] travou =
        [
            "18:54:40.971: ==== Streaming Start ===============================================",
            "19:31:57.079: Output 'adv_stream': Total frames output: 134120",
            "19:31:57.079: Output 'adv_stream': Total drawn frames: 132113 (134253 attempted)",
            "19:31:57.079: Output 'adv_stream': Number of lagged frames due to rendering lag/stalls: 2140 (1.6%)",
            "19:35:26.155: Video stopped, number of skipped frames due to encoding lag: 3727/146793 (2.5%)",
        ];
        j.Relatorio = RegrasTeste.Avaliar(LeitorLogObs.UltimaSessao(travou), 3);
        j.IrPara(3); Application.DoEvents(); Capturar(j, "5-teste-reprovado");
        var descer = j.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<FlowLayoutPanel>()).SelectMany(p => p.Controls.OfType<Button>()).Single(b => b.Text.StartsWith("Descer"));
        descer.PerformClick(); Application.DoEvents();
        Assert.Equal(2, j.Esc.Qualidade);
        Assert.Contains("Configurar", Proximo(j).Text);   // voltou ao resumo
        j.Close();
    });
}
