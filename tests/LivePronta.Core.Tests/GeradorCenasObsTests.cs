using System.Text.Json.Nodes;
using LivePronta.Core;

namespace LivePronta.Core.Tests;

public sealed class GeradorCenasObsTests : IDisposable
{
    private readonly string _obs = Path.Combine(Path.GetTempPath(), "wabest-teste-cenas-" + Guid.NewGuid().ToString("N"));
    public GeradorCenasObsTests() => Directory.CreateDirectory(_obs);
    public void Dispose() { try { Directory.Delete(_obs, true); } catch { } }

    private string Scenes => Path.Combine(_obs, "basic", "scenes");

    [Fact]
    public void Colecao_tem_as_tres_cenas_e_o_audio_escolhido()
    {
        var arq = GeradorCenasObs.Gerar(_obs, 1920, 1080, new AudioCenas("{saida-headset}", "{mic-headset}"));
        var j = JsonNode.Parse(File.ReadAllText(arq))!;

        Assert.Equal("WABEST Live Pronta", (string?)j["name"]);
        Assert.Equal(["Jogo", "Tela inteira", "Já volto"], j["scene_order"]!.AsArray().Select(x => (string?)x!["name"]));
        Assert.Equal("Jogo", (string?)j["current_scene"]);
        Assert.Equal("{saida-headset}", (string?)j["DesktopAudioDevice1"]!["settings"]!["device_id"]);
        Assert.Equal("{mic-headset}", (string?)j["AuxAudioDevice1"]!["settings"]!["device_id"]);
        Assert.Equal(1080, (int)j["resolution"]!["y"]!);

        // cada item de cena aponta para uma fonte que existe
        var fontes = j["sources"]!.AsArray();
        var uuids = fontes.Select(f => (string?)f!["uuid"]).ToHashSet();
        foreach (var cena in fontes.Where(f => (string?)f!["id"] == "scene"))
            foreach (var item in cena!["settings"]!["items"]!.AsArray())
                Assert.Contains((string?)item!["source_uuid"], uuids);

        // nenhuma fonte de internet nem identidade de canal: só capturas, fundo e texto
        Assert.All(fontes, f => Assert.Contains((string?)f!["id"], new[] { "scene", "game_capture", "monitor_capture", "color_source", "text_gdiplus" }));
    }

    [Fact]
    public void Audio_do_PC_usa_o_padrao_do_Windows()
    {
        var o = new OpcaoAudio("Áudio/mic padrão", new DispositivoAudio(TipoAudio.Saida, "Alto-falantes", "Realtek", "x"), null, true);
        Assert.Equal(AudioCenas.PadraoDoWindows, AudioCenas.De(o));
        Assert.Equal(AudioCenas.PadraoDoWindows, AudioCenas.De(null));
    }

    [Fact]
    public void Colecao_anterior_do_programa_vira_copia_e_as_outras_nao_mudam()
    {
        Directory.CreateDirectory(Scenes);
        var outra = Path.Combine(Scenes, "YouTube_FullHD.json");
        File.WriteAllText(outra, "cenas do canal");

        GeradorCenasObs.Gerar(_obs, 1920, 1080, AudioCenas.PadraoDoWindows, new DateTime(2026, 12, 21, 10, 0, 0));
        GeradorCenasObs.Gerar(_obs, 1920, 1080, AudioCenas.PadraoDoWindows, new DateTime(2026, 12, 21, 10, 5, 0));

        Assert.True(File.Exists(Path.Combine(Scenes, "WABEST_Live_Pronta.json.antes-20261221-100500")));
        Assert.Equal("cenas do canal", File.ReadAllText(outra));
    }

    [Fact]
    public void Detecta_quem_ja_tem_cenas_proprias()
    {
        Assert.False(GeradorCenasObs.TemCenasProprias(_obs));                         // OBS sem pasta de cenas
        Directory.CreateDirectory(Scenes);
        File.WriteAllText(Path.Combine(Scenes, "Sem_titulo.json"),                    // OBS recém-instalado: 1 cena vazia
            """{"sources":[{"id":"scene","settings":{"items":[]}}]}""");
        GeradorCenasObs.Gerar(_obs, 1920, 1080, AudioCenas.PadraoDoWindows);          // a do programa não conta
        Assert.False(GeradorCenasObs.TemCenasProprias(_obs));

        File.WriteAllText(Path.Combine(Scenes, "Minhas.json"),
            """{"sources":[{"id":"scene","settings":{"items":[{"name":"Jogo"}]}}]}""");
        Assert.True(GeradorCenasObs.TemCenasProprias(_obs));
    }

    [Fact]
    public void Ativar_com_cenas_troca_tambem_a_colecao()
    {
        var ini = Path.Combine(_obs, "user.ini");
        File.WriteAllLines(ini, ["[Basic]", "Profile=X", "ProfileDir=X", "SceneCollection=YouTube FullHD", "SceneCollectionFile=YouTube_FullHD"]);
        GeradorPerfilObs.Ativar(_obs, new DateTime(2026, 12, 21, 12, 0, 0), ativarCenas: true);
        var l = File.ReadAllLines(ini);
        Assert.Contains("SceneCollection=WABEST Live Pronta", l);
        Assert.Contains("SceneCollectionFile=WABEST_Live_Pronta", l);
    }
}
