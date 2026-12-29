using LivePronta.Core;

namespace LivePronta.Core.Tests;

public sealed class EscolhasTests : IDisposable
{
    private readonly string _arq = Path.Combine(Path.GetTempPath(), "wabest-escolhas-" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { try { File.Delete(_arq); } catch { } }

    private static Veredito VereditoPcForte(double upload) => CalculadoraVeredito.Calcular(new Diagnostico(
        new InfoSistema("Windows 11", "24H2", 26100, true), new InfoProcessador("CPU", 8, 16), 16,
        [ClassificadorPlacaVideo.Classificar("NVIDIA GeForce RTX 4060")], new InfoObs(true, new Version(31, 1), "x"),
        new InfoRede(TipoConexao.Cabo, "Ethernet", null, null), upload));

    private static Escolhas Completa() => new()
    {
        YouTube = true, YouTubePelaConta = false, ChaveYouTube = "yt", Twitch = true, ChaveTwitch = "tw",
        Outra = true, ChaveOutra = "st", NomeOutra = "Starvios", ServidorOutra = "rtmp://hls-eu1.starvios.com:1936/live",
        Qualidade = 3, Audio = "Fuxi-H6",
    };

    [Fact]
    public void Escolha_completa_pode_seguir_sem_mensagens()
    {
        var (pode, msgs) = RegrasEscolhas.Validar(Completa(), VereditoPcForte(40), 40);
        Assert.True(pode);
        Assert.Empty(msgs);
    }

    [Fact]
    public void Falta_de_chave_ou_servidor_impede_e_avisa()
    {
        var e = Completa(); e.ChaveTwitch = ""; e.Kick = true; e.ChaveKick = "k";
        var (pode, msgs) = RegrasEscolhas.Validar(e, null, null);
        Assert.False(pode);
        Assert.Contains(msgs, m => m.StartsWith("Twitch: cole a chave"));
        Assert.Contains(msgs, m => m.StartsWith("Kick: cole o servidor"));
    }

    [Fact]
    public void YouTube_pela_conta_dispensa_a_chave_e_pela_chave_exige()
    {
        var e = new Escolhas { YouTube = true, Audio = "x" };
        Assert.True(e.YouTubePelaConta);
        Assert.True(RegrasEscolhas.Validar(e, null, null).PodeSeguir);

        e.ChaveYouTube = "colada-antes";
        Assert.Equal("", e.Destinos().Single().Chave);   // pela conta, uma chave esquecida no campo não vai para o OBS

        e.YouTubePelaConta = false; e.ChaveYouTube = "";
        Assert.False(RegrasEscolhas.Validar(e, null, null).PodeSeguir);
    }

    [Fact]
    public void Servidor_sem_rtmp_impede()
    {
        var e = Completa(); e.ServidorOutra = "hls-eu1.starvios.com/live";
        Assert.False(RegrasEscolhas.Validar(e, null, null).PodeSeguir);
    }

    [Fact]
    public void Nada_marcado_impede() =>
        Assert.False(RegrasEscolhas.Validar(new Escolhas(), null, null).PodeSeguir);

    [Fact]
    public void Acima_do_recomendado_so_avisa_sem_impedir()
    {
        var e = Completa(); e.Qualidade = 3;
        var (pode, msgs) = RegrasEscolhas.Validar(e, VereditoPcForte(12), 12);   // 12 Mbps: recomendado até 2 plataformas
        Assert.True(pode);
        Assert.Contains(msgs, m => m.Contains("até 2 plataforma"));
        Assert.Contains(msgs, m => m.Contains("Risco de travar"));
    }

    [Fact]
    public void Sugerida_segue_o_veredito()
    {
        Assert.Equal(3, RegrasEscolhas.Sugerida(VereditoPcForte(30), 3));                 // PC forte, 25+ Mbps: 1080p 60
        Assert.Equal(1, RegrasEscolhas.Sugerida(VereditoPcForte(20), 3));                 // 15 a 25 Mbps em 3: 720p 3500
    }

    [Fact]
    public void Arquivo_salvo_lembra_a_escolha_e_nunca_guarda_chaves()
    {
        var e = Completa(); e.ChaveYouTube = "SEGREDO-YT"; e.ChaveOutra = "SEGREDO-ST";
        e.CameraNoJogo = PosicaoCamera.CantoEsquerdo;
        RegrasEscolhas.Salvar(e, _arq);

        var texto = File.ReadAllText(_arq);
        Assert.DoesNotContain("SEGREDO", texto);

        var c = RegrasEscolhas.Carregar(_arq);
        Assert.Equal(PosicaoCamera.CantoEsquerdo, c.CameraNoJogo);
        Assert.False(c.YouTubePelaConta);
        Assert.True(c.YouTube && c.Twitch && c.Outra && !c.Kick);
        Assert.Equal("Starvios", c.NomeOutra);
        Assert.Equal(3, c.Qualidade);
        Assert.Equal("Fuxi-H6", c.Audio);
        Assert.Equal("", c.ChaveYouTube);
    }

    [Fact]
    public void Sem_arquivo_comeca_com_YouTube_marcado() =>
        Assert.True(RegrasEscolhas.Carregar(_arq).YouTube);
}
