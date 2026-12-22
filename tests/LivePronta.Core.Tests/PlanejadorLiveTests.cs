using LivePronta.Core;

namespace LivePronta.Core.Tests;

public class PlanejadorLiveTests
{
    private static readonly InfoPlacaVideo Arc = ClassificadorPlacaVideo.Classificar("Intel(R) Arc(TM) Graphics");
    private static readonly InfoPlacaVideo Gtx1650 = ClassificadorPlacaVideo.Classificar("NVIDIA GeForce GTX 1650");
    private static readonly Version Obs31 = new(31, 1);

    private static Destino YT => new(Plataforma.YouTube, "chave-yt");
    private static Destino Tw => new(Plataforma.Twitch, "chave-tw");
    private static Destino Ki => new(Plataforma.Kick, "chave-ki", "rtmps://exemplo.kick:443/app/");
    private static Destino Starvios => new(Plataforma.Outra, "chave-st", "rtmp://hls-eu1.starvios.com:1936/live", "Starvios");

    [Fact]
    public void YouTube_e_a_principal_e_as_outras_vao_pelo_plugin()
    {
        var p = PlanejadorLive.Planejar([Tw, YT, Ki], CalculadoraVeredito.Q720p30Alta, Gtx1650, false, 20, Obs31);
        Assert.Equal(Plataforma.YouTube, p.Principal.Plataforma);
        Assert.Equal([Plataforma.Twitch, Plataforma.Kick], p.Adicionais.Select(d => d.Plataforma));
        Assert.Equal(1, p.Codificacoes);
        Assert.Equal("obs_nvenc_h264_tex", p.CodificacaoPrincipal.IdObs);
    }

    [Fact]
    public void Sem_YouTube_a_principal_e_a_primeira_na_ordem_e_nao_vai_em_dobro()
    {
        var p = PlanejadorLive.Planejar([Starvios, Ki, Tw], CalculadoraVeredito.Q720p30Alta, Gtx1650, false, 20, Obs31);
        Assert.Equal(Plataforma.Twitch, p.Principal.Plataforma);
        Assert.DoesNotContain(p.Adicionais, d => d.Plataforma == Plataforma.Twitch);
        Assert.Equal(2, p.Adicionais.Count);
    }

    [Fact]
    public void Destino_sem_chave_ou_sem_servidor_fica_de_fora_com_aviso()
    {
        var p = PlanejadorLive.Planejar(
            [YT, new Destino(Plataforma.Twitch, " "), new Destino(Plataforma.Kick, "k")],
            CalculadoraVeredito.Q720p30Alta, Gtx1650, false, 20, Obs31);
        Assert.Empty(p.Adicionais);
        Assert.Contains(p.Avisos, a => a.StartsWith("Twitch: falta colar a chave"));
        Assert.Contains(p.Avisos, a => a.StartsWith("Kick: falta colar o servidor"));
    }

    [Fact]
    public void Sem_nenhuma_chave_da_erro() =>
        Assert.Throws<InvalidOperationException>(() =>
            PlanejadorLive.Planejar([new Destino(Plataforma.YouTube, "")], CalculadoraVeredito.Q720p30, Gtx1650, false, 20, Obs31));

    [Fact]
    public void Pc_forte_com_AV1_manda_YouTube_em_AV1_e_as_outras_num_H264_compartilhado()
    {
        var p = PlanejadorLive.Planejar([YT, Tw, Ki], CalculadoraVeredito.Q1080p60, Arc, true, 30, Obs31);
        Assert.True(p.CodificacaoPrincipal.Av1);
        Assert.Equal("obs_qsv11_av1", p.CodificacaoPrincipal.IdObs);
        Assert.Equal(2, p.Codificacoes);
        Assert.Equal("obs_qsv11_v2", p.CodificacaoCompartilhada!.IdObs);
        Assert.Equal(6000, p.CodificacaoPrincipal.Kbps);
    }

    [Fact]
    public void Placa_com_AV1_mas_PC_que_nao_e_forte_fica_em_H264_unico()
    {
        var p = PlanejadorLive.Planejar([YT, Tw], CalculadoraVeredito.Q720p30Alta, Arc, false, 30, Obs31);
        Assert.False(p.CodificacaoPrincipal.Av1);
        Assert.Equal(1, p.Codificacoes);
    }

    [Fact]
    public void So_YouTube_em_PC_forte_sobe_ate_10000_com_folga_de_upload()
    {
        var p = PlanejadorLive.Planejar([YT], CalculadoraVeredito.Q1080p60, Arc, true, 40, Obs31);
        Assert.Equal(10000, p.CodificacaoPrincipal.Kbps);
        Assert.Equal(1, p.Codificacoes);
    }

    [Fact]
    public void Uma_plataforma_com_upload_curto_respeita_a_folga_de_30_por_cento()
    {
        var p = PlanejadorLive.Planejar([Tw], CalculadoraVeredito.Q720p30, Gtx1650, false, 7, Obs31);
        Assert.Equal(4500, p.CodificacaoPrincipal.Kbps);   // 70% de 7 Mbps = 4.900, arredondado para baixo de 500 em 500
    }

    [Fact]
    public void Uma_plataforma_que_nao_e_YouTube_tem_teto_de_6000()
    {
        var p = PlanejadorLive.Planejar([Tw], CalculadoraVeredito.Q1080p60, Arc, true, 100, Obs31);
        Assert.Equal(6000, p.CodificacaoPrincipal.Kbps);
        Assert.False(p.CodificacaoPrincipal.Av1);
    }

    [Theory]
    [InlineData(TipoCodificador.Nvenc, false, 30, "jim_nvenc")]
    [InlineData(TipoCodificador.Nvenc, false, 31, "obs_nvenc_h264_tex")]
    [InlineData(TipoCodificador.Nvenc, true, 31, "obs_nvenc_av1_tex")]
    [InlineData(TipoCodificador.Amf, false, 31, "h264_texture_amf")]
    [InlineData(TipoCodificador.X264, false, 31, "obs_x264")]
    public void Ids_dos_codificadores(TipoCodificador tipo, bool av1, int obs, string esperado) =>
        Assert.Equal(esperado, PlanejadorLive.IdCodificador(tipo, av1, new Version(obs, 0)));

    [Fact]
    public void Sem_codificador_de_placa_usa_x264_e_avisa()
    {
        var p = PlanejadorLive.Planejar([YT], CalculadoraVeredito.Q720p30, ClassificadorPlacaVideo.Classificar("NVIDIA GeForce MX450"), false, 10, Obs31);
        Assert.Equal("obs_x264", p.CodificacaoPrincipal.IdObs);
        Assert.Contains(p.Avisos, a => a.Contains("x264"));
    }

    [Fact]
    public void Texto_do_destino_nunca_mostra_a_chave()
    {
        var d = new Destino(Plataforma.Twitch, "live_123_SEGREDO");
        Assert.DoesNotContain("SEGREDO", d.ToString());
        Assert.DoesNotContain("SEGREDO", PlanejadorLive.Planejar([d], CalculadoraVeredito.Q720p30, Gtx1650, false, 10, Obs31).ToString());
    }

    [Theory]
    [InlineData("Intel(R) Arc(TM) Graphics", true)]
    [InlineData("NVIDIA GeForce RTX 4060 Laptop GPU", true)]
    [InlineData("NVIDIA GeForce RTX 3060", false)]
    [InlineData("AMD Radeon RX 7600", true)]
    [InlineData("AMD Radeon RX 6600M", false)]
    [InlineData("AMD Radeon 780M", true)]
    [InlineData("Intel(R) Iris(R) Xe Graphics", false)]
    public void Detecta_placas_que_codificam_AV1(string nome, bool av1) =>
        Assert.Equal(av1, ClassificadorPlacaVideo.Classificar(nome).CodificaAv1);
}
