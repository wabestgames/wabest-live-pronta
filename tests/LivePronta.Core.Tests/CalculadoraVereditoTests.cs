using LivePronta.Core;

namespace LivePronta.Core.Tests;

public class CalculadoraVereditoTests
{
    private static Diagnostico Pc(
        double? upload,
        string placa = "NVIDIA GeForce GTX 1650",
        int nucleos = 4,
        double memoria = 8,
        InfoRede? rede = null,
        Version? obs = null) =>
        new(
            new InfoSistema("Windows 11 Core", "24H2", 26100, true),
            new InfoProcessador("CPU de teste", nucleos, nucleos * 2),
            memoria,
            [ClassificadorPlacaVideo.Classificar(placa)],
            new InfoObs(true, obs ?? new Version(31, 1), @"C:\obs"),
            rede ?? new InfoRede(TipoConexao.Cabo, "Ethernet", null, null),
            upload);

    private static Diagnostico PcForte(double? upload) =>
        Pc(upload, "NVIDIA GeForce RTX 4060", nucleos: 8, memoria: 16);

    [Theory]
    [InlineData(4.9, 0)]
    [InlineData(5, 1)]
    [InlineData(9.9, 1)]
    [InlineData(10, 2)]
    [InlineData(15, 3)]
    [InlineData(40, 3)]
    public void Faixas_de_upload_dao_o_maximo_de_plataformas(double upload, int esperado) =>
        Assert.Equal(esperado, CalculadoraVeredito.MaxPlataformas(upload));

    [Fact]
    public void Notebook_com_duas_placas_mostra_as_duas_e_diz_qual_codifica()
    {
        // caso do 1º testador: i7-7700HQ com HD 630 e GTX 1050 Ti
        var d = new Diagnostico(new InfoSistema("Windows 10", "22H2", 19045, true), new InfoProcessador("i7-7700HQ", 4, 8), 16,
            [ClassificadorPlacaVideo.Classificar("Intel(R) HD Graphics 630"), ClassificadorPlacaVideo.Classificar("NVIDIA GeForce GTX 1050 Ti"),
             ClassificadorPlacaVideo.Classificar("Parsec Virtual Display Adapter")],
            new InfoObs(true, new Version(33, 0, 3), "x"), new InfoRede(TipoConexao.Cabo, "Ethernet", null, null), 300);
        var item = CalculadoraVeredito.Calcular(d).Itens.Single(i => i.Item == "Codificador de vídeo");
        Assert.Contains("HD Graphics 630", item.Encontrado);
        Assert.Contains("Também encontrada: NVIDIA GeForce GTX 1050 Ti", item.Observacao);
        Assert.DoesNotContain("Parsec", item.Observacao);
    }

    [Fact]
    public void Pc_comum_com_25_mbps_recebe_1080p30_em_3_plataformas()
    {
        var v = CalculadoraVeredito.Calcular(Pc(25));
        Assert.True(v.AtendeMinimo);
        Assert.False(v.PcForte);
        Assert.Equal(CalculadoraVeredito.Q1080p30, v.Sugestoes[2].Qualidade);
    }

    [Fact]
    public void Pc_forte_com_25_mbps_recebe_1080p60_em_3_plataformas()
    {
        var v = CalculadoraVeredito.Calcular(PcForte(25));
        Assert.True(v.PcForte);
        Assert.All(v.Sugestoes, s => Assert.Equal(CalculadoraVeredito.Q1080p60, s.Qualidade));
    }

    [Fact]
    public void Pc_forte_com_20_mbps_recebe_1080p60_ate_2_e_720p_em_3()
    {
        var v = CalculadoraVeredito.Calcular(PcForte(20));
        Assert.Equal(CalculadoraVeredito.Q1080p60, v.Sugestoes[0].Qualidade);
        Assert.Equal(CalculadoraVeredito.Q1080p60, v.Sugestoes[1].Qualidade);
        Assert.Equal(CalculadoraVeredito.Q720p30Alta, v.Sugestoes[2].Qualidade);
    }

    [Fact]
    public void Pc_forte_com_9_mbps_recebe_1080p60_em_1_plataforma_so()
    {
        var v = CalculadoraVeredito.Calcular(PcForte(9));
        Assert.Equal(1, v.MaxPlataformas);
        Assert.Equal(CalculadoraVeredito.Q1080p60, v.Sugestoes[0].Qualidade);
        Assert.False(v.Sugestoes[1].DentroDoRecomendado);
        Assert.Null(v.Sugestoes[1].Qualidade);
    }

    [Fact]
    public void Wifi_2_4_ghz_fica_abaixo_do_minimo()
    {
        var v = CalculadoraVeredito.Calcular(Pc(30, rede: new InfoRede(TipoConexao.WiFi, "Wi-Fi", 2.4, 90)));
        Assert.False(v.AtendeMinimo);
        Assert.Empty(v.Sugestoes);
    }

    [Fact]
    public void Wifi_5_ghz_com_sinal_forte_atende()
    {
        var v = CalculadoraVeredito.Calcular(Pc(30, rede: new InfoRede(TipoConexao.WiFi, "Wi-Fi", 5, 85)));
        Assert.True(v.AtendeMinimo);
    }

    [Fact]
    public void Obs_antigo_fica_abaixo_do_minimo() =>
        Assert.False(CalculadoraVeredito.Calcular(Pc(30, obs: new Version(29, 1))).AtendeMinimo);

    [Fact]
    public void Placa_sem_codificador_fica_abaixo_do_minimo() =>
        Assert.False(CalculadoraVeredito.Calcular(Pc(30, placa: "NVIDIA GeForce MX450")).AtendeMinimo);

    [Fact]
    public void Sem_upload_medido_atende_mas_nao_sugere()
    {
        var v = CalculadoraVeredito.Calcular(Pc(null));
        Assert.True(v.AtendeMinimo);
        Assert.Empty(v.Sugestoes);
    }

    [Theory]
    [InlineData("    Canal                  : 36\r\n    Sinal                  : 88%\r\n", 5, 88)]
    [InlineData("    Channel                : 6\r\n    Signal                 : 54%\r\n", 2.4, 54)]
    [InlineData("    Banda                  : 5 GHz\r\n    Canal                  : 149\r\n    Sinal                  : 70% \r\n", 5, 70)]
    public void Le_banda_e_sinal_do_netsh(string saida, double banda, int sinal)
    {
        var (b, s) = LeitorComputador.LerWiFi(saida);
        Assert.Equal(banda, b);
        Assert.Equal(sinal, s);
    }
}
