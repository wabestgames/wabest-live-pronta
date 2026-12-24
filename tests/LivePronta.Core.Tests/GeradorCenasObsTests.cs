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
    public void Colecao_tem_as_cinco_cenas_e_o_audio_escolhido()
    {
        var arq = GeradorCenasObs.Gerar(_obs, 1920, 1080, new AudioCenas("{saida-headset}", "{mic-headset}"));
        var j = JsonNode.Parse(File.ReadAllText(arq))!;

        Assert.Equal("WABEST Live Pronta", (string?)j["name"]);
        Assert.Equal(["Live iniciando", "Bate-papo", "Gameplay", "Pausa", "Live encerrada"], j["scene_order"]!.AsArray().Select(x => (string?)x!["name"]));
        Assert.Equal("Live iniciando", (string?)j["current_scene"]);
        Assert.Equal("{saida-headset}", (string?)j["DesktopAudioDevice1"]!["settings"]!["device_id"]);
        Assert.Null(j["AuxAudioDevice1"]);   // o microfone não é global: fica fora da abertura, da pausa e do fim
        Assert.Equal(1080, (int)j["resolution"]!["y"]!);

        // cada item de cena aponta para uma fonte que existe
        var fontes = j["sources"]!.AsArray();
        var uuids = fontes.Select(f => (string?)f!["uuid"]).ToHashSet();
        foreach (var cena in fontes.Where(f => (string?)f!["id"] == "scene"))
            foreach (var item in cena!["settings"]!["items"]!.AsArray())
                Assert.Contains((string?)item!["source_uuid"], uuids);

        Assert.Equal("{mic-headset}", (string?)fontes.Single(f => (string?)f!["name"] == "Microfone")!["settings"]!["device_id"]);
        Assert.Equal(["Bate-papo", "Gameplay"], fontes.Where(f => (string?)f!["id"] == "scene"
            && f["settings"]!["items"]!.AsArray().Any(i => (string?)i!["name"] == "Microfone")).Select(f => (string?)f!["name"]));
        Assert.Equal(fontes.Count, fontes.Select(f => (string?)f!["name"]).Distinct().Count());   // o OBS exige nomes únicos

        // o chat vem sem endereço: nenhuma página é aberta sem a pessoa escolher
        Assert.Equal("", (string?)fontes.Single(f => (string?)f!["id"] == "browser_source")!["settings"]!["url"]);
        Assert.All(fontes, f => Assert.Contains((string?)f!["id"], new[] { "scene", "game_capture", "monitor_capture", "image_source", "text_gdiplus", "dshow_input", "browser_source", "wasapi_input_capture" }));
    }

    [Theory]
    [InlineData(PosicaoCamera.CentroDeBaixo, 800, "moldura-camera-centro.png")]
    [InlineData(PosicaoCamera.CantoEsquerdo, 48, "moldura-camera-canto.png")]
    public void Camera_do_gameplay_fica_onde_a_pessoa_escolheu(PosicaoCamera p, int x, string moldura)
    {
        var fontes = JsonNode.Parse(File.ReadAllText(GeradorCenasObs.Gerar(_obs, 1920, 1080, AudioCenas.PadraoDoWindows, camera: p)))!["sources"]!.AsArray();
        var itens = fontes.Single(f => (string?)f!["name"] == "Gameplay" && (string?)f["id"] == "scene")!["settings"]!["items"]!.AsArray();
        Assert.Equal(x, (double)itens.Single(i => (string?)i!["name"] == "Câmera")!["pos"]!["x"]!);
        Assert.EndsWith(moldura, (string?)fontes.Single(f => (string?)f!["name"] == "Moldura da câmera")!["settings"]!["file"]);
    }

    [Fact]
    public void Em_720p_as_posicoes_acompanham_a_tela()
    {
        var j = GeradorCenasObs.Colecao(1280, 720, AudioCenas.PadraoDoWindows, "x");
        foreach (var i in j["sources"]!.AsArray().Where(f => (string?)f!["id"] == "scene").SelectMany(c => c!["settings"]!["items"]!.AsArray()))
        {
            Assert.InRange((double)i!["pos"]!["x"]! + (double)i["bounds"]!["x"]!, 0, 1280.01);
            Assert.InRange((double)i["pos"]!["y"]! + (double)i["bounds"]!["y"]!, 0, 720.01);
        }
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
