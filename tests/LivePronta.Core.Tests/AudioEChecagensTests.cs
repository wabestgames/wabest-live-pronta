using LivePronta.Core;

namespace LivePronta.Core.Tests;

public class AudioEChecagensTests
{
    private static DispositivoAudio S(string nome, string intf, string id) => new(TipoAudio.Saida, nome, intf, "{0.0.0.00000000}." + id);
    private static DispositivoAudio E(string nome, string intf, string id) => new(TipoAudio.Entrada, nome, intf, "{0.0.1.00000000}." + id);

    // Parecido com o notebook do canal: alto-falantes Realtek, microfones Intel, um headset USB, Voicemeeter e monitor HDMI.
    private static readonly DispositivoAudio[] Notebook =
    [
        S("Alto-falantes", "Realtek(R) Audio", "rt"),
        E("Grupo de microfones", "Tecnologia Intel® Smart Sound para microfones digitais", "intel"),
        S("Fone de ouvido", "Fuxi-H3", "fx-s"),
        E("Microfone", "Fuxi-H3", "fx-e"),
        S("Voicemeeter Input", "VB-Audio Voicemeeter VAIO", "vm"),
        E("Voicemeeter Out B1", "VB-Audio Voicemeeter VAIO", "vm-e"),
        S("PHL 221V8", "Intel(R) Display Audio", "hdmi"),
    ];

    [Fact]
    public void Headset_e_saida_com_microfone_na_mesma_interface_e_o_computador_vem_por_ultimo()
    {
        var o = ClassificadorAudio.Opcoes(Notebook, "{0.0.0.00000000}.rt", "{0.0.1.00000000}.intel");
        Assert.Equal(["Fuxi-H3", "Áudio/mic padrão"], o.Select(x => x.Nome));
        Assert.Equal("{0.0.1.00000000}.fx-e", o[0].Entrada!.Id);
        Assert.True(o[1].AudioDoComputador);
        Assert.Equal("{0.0.1.00000000}.intel", o[1].Entrada!.Id);
    }

    [Fact]
    public void Caso_real_do_notebook_do_canal_em_21_12()
    {
        DispositivoAudio[] reais =
        [
            S("Voicemeeter VAIO3 Input", "VB-Audio Voicemeeter VAIO", "v1"), S("Voicemeeter AUX Input", "VB-Audio Voicemeeter VAIO", "v2"),
            S("Alto-falantes", "Steam Streaming Microphone", "st1"), S("Alto-falantes", "Fuxi-H6", "fx"),
            S("Alto-falantes", "Steam Streaming Speakers", "st2"), S("ARZOPA", "HD Audio Driver for Display Audio", "arz"),
            S("Alto-falantes", "Realtek(R) Audio", "rt"), S("PHL 221V8", "HD Audio Driver for Display Audio", "phl"),
            E("Microfone", "Fuxi-H6", "fx-m"), E("Grupo de microfones", "Tecnologia Intel® Smart Sound para microfones digitais", "intel"),
            E("Microfone", "Steam Streaming Microphone", "st-m"), E("Voicemeeter Out B1", "VB-Audio Voicemeeter VAIO", "vb1"),
        ];
        var o = ClassificadorAudio.Opcoes(reais, null, null);
        Assert.Equal(["Fuxi-H6", "Áudio/mic padrão"], o.Select(x => x.Nome));
        Assert.Equal("{0.0.1.00000000}.intel", o[1].Entrada!.Id);
    }

    [Fact]
    public void Virtuais_e_monitor_nunca_aparecem()
    {
        var o = ClassificadorAudio.Opcoes(Notebook, "{0.0.0.00000000}.vm", null);
        Assert.DoesNotContain(o, x => x.Saida.NomeCompleto.Contains("Voicemeeter") || x.Saida.NomeCompleto.Contains("Display Audio"));
        Assert.Equal("{0.0.0.00000000}.rt", o.Last().Saida.Id);   // padrão virtual é ignorado e cai no áudio embutido
    }

    [Fact]
    public void Fone_bluetooth_sem_microfone_tambem_aparece()
    {
        var o = ClassificadorAudio.Opcoes([S("Fone de ouvido", "JBL Tune 510BT", "bt"), S("Alto-falantes", "Realtek(R) Audio", "rt")], null, null);
        Assert.Contains(o, x => x.Nome == "JBL Tune 510BT" && !x.TemMicrofone);
    }

    [Fact]
    public void Ajustes_so_listam_o_que_esta_diferente()
    {
        Assert.Empty(RegrasAjustes.Mudancas("fone", new EstadoAjustes(48000, false, null)));
        var m = RegrasAjustes.Mudancas("microfone", new EstadoAjustes(44100, true, true));
        Assert.Equal(3, m.Count);
        Assert.Contains(m, x => x.Contains("48.000 Hz") && x.Contains("44.100"));
    }

    [Fact]
    public void Textos_saem_em_portugues_mesmo_com_Windows_em_ingles()
    {
        var antes = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            Assert.Contains("44.100", RegrasAjustes.Mudancas("microfone", new EstadoAjustes(44100, false, null))[0]);
            Assert.Contains("2,4 GHz", RegrasChecagens.Avaliar(Pc(rede: new InfoRede(TipoConexao.WiFi, "Wi-Fi", 2.4, 90)))
                .Concat(RegrasChecagens.Avaliar(Pc(rede: new InfoRede(TipoConexao.WiFi, "Wi-Fi", 6, 90)))).First(c => c.Item == "Wi-Fi").Mensagem);
            Assert.Contains("6 GHz", RegrasChecagens.Avaliar(Pc(rede: new InfoRede(TipoConexao.WiFi, "Wi-Fi", 6, 90))).Single(c => c.Item == "Wi-Fi").Mensagem);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = antes; }
    }

    private static SituacaoPc Pc(bool? tomada = true, InfoRede? rede = null, string[]? proc = null, bool wu = false, bool obs = false) =>
        new(tomada, rede ?? new InfoRede(TipoConexao.WiFi, "Wi-Fi", 5, 85), proc ?? [], wu, obs);

    [Fact]
    public void Tudo_certo_nao_gera_aviso() =>
        Assert.All(RegrasChecagens.Avaliar(Pc()), c => Assert.Equal(Gravidade.Ok, c.Gravidade));

    [Fact]
    public void OBS_aberto_impede_a_configuracao() =>
        Assert.Contains(RegrasChecagens.Avaliar(Pc(obs: true)), c => c.Gravidade == Gravidade.Impede && c.Item == "OBS");

    [Fact]
    public void Bateria_wifi_fraco_downloads_e_sincronizacao_viram_avisos()
    {
        var c = RegrasChecagens.Avaliar(Pc(false, new InfoRede(TipoConexao.WiFi, "Wi-Fi", 2.4, 90), ["steam", "qbittorrent", "OneDrive", "explorer"]));
        var avisos = c.Where(x => x.Gravidade == Gravidade.Aviso).Select(x => x.Item).ToList();
        Assert.Equal(["Energia", "Wi-Fi", "Downloads", "Sincronização"], avisos);
        Assert.Contains("Steam, qBittorrent", c.Single(x => x.Item == "Downloads").Mensagem);
    }

    [Fact]
    public void Sinal_fraco_em_5_ghz_avisa_e_desktop_sem_bateria_nao_fala_de_energia()
    {
        var c = RegrasChecagens.Avaliar(Pc(null, new InfoRede(TipoConexao.WiFi, "Wi-Fi", 5, 55)));
        Assert.Contains(c, x => x.Item == "Wi-Fi" && x.Mensagem.Contains("55%"));
        Assert.DoesNotContain(c, x => x.Item == "Energia");
    }
}
