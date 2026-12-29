using System.Text.Json.Nodes;
using LivePronta.Core;

namespace LivePronta.Core.Tests;

/// <summary>Tudo numa pasta temporária: nenhum teste toca o OBS de verdade.</summary>
public sealed class GeradorPerfilObsTests : IDisposable
{
    private readonly string _obs = Path.Combine(Path.GetTempPath(), "wabest-teste-obs-" + Guid.NewGuid().ToString("N"));
    private static readonly InfoPlacaVideo Arc = ClassificadorPlacaVideo.Classificar("Intel(R) Arc(TM) Graphics");
    private static readonly InfoPlacaVideo Gtx1650 = ClassificadorPlacaVideo.Classificar("NVIDIA GeForce GTX 1650");

    public GeradorPerfilObsTests() => Directory.CreateDirectory(_obs);
    public void Dispose() { try { Directory.Delete(_obs, true); } catch { } }

    private static Destino YT => new(Plataforma.YouTube, "chave-yt");
    private static Destino Tw => new(Plataforma.Twitch, "chave-tw");
    private static Destino Starvios => new(Plataforma.Outra, "chave-st", "rtmp://hls-eu1.starvios.com:1936/live", "Starvios");

    private static JsonNode Ler(string arquivo) => JsonNode.Parse(File.ReadAllText(arquivo))!;

    [Fact]
    public void Cria_o_perfil_com_os_arquivos_do_OBS()
    {
        var plano = PlanejadorLive.Planejar([YT, Tw, Starvios], CalculadoraVeredito.Q720p30Alta, Gtx1650, false, 20, new Version(31, 1));
        var pasta = GeradorPerfilObs.Gerar(plano, _obs);

        var ini = File.ReadAllText(Path.Combine(pasta, "basic.ini"));
        Assert.Contains("Name=WABEST Live Pronta", ini);
        Assert.Contains("Encoder=obs_nvenc_h264_tex", ini);
        Assert.Contains("OutputCX=1280", ini);
        Assert.Contains("FPSCommon=30", ini);
        Assert.Contains("SampleRate=48000", ini);

        var svc = Ler(Path.Combine(pasta, "service.json"));
        Assert.Equal("YouTube - RTMPS", (string?)svc["settings"]!["service"]);
        Assert.Equal(3500, (int)Ler(Path.Combine(pasta, "streamEncoder.json"))["bitrate"]!);

        var multi = Ler(Path.Combine(pasta, "obs-multi-rtmp.json"));
        var alvos = multi["targets"]!.AsArray();
        Assert.Equal(["Twitch", "Starvios"], alvos.Select(a => (string)a!["name"]!));
        Assert.All(alvos, a => Assert.Equal(GeradorPerfilObs.IdEncoderDoObs, (string?)a!["video-config"]));
        Assert.All(alvos, a => Assert.True((bool)a!["sync-start"]! && (bool)a!["sync-stop"]! && (bool)a!["enabled"]!));
        Assert.Empty(multi["video_configs"]!.AsArray());
        Assert.Equal("rtmp://live.twitch.tv/app", (string?)alvos[0]!["service-param"]!["server"]);
    }

    [Fact]
    public void Com_AV1_as_outras_plataformas_compartilham_um_H264_proprio()
    {
        var plano = PlanejadorLive.Planejar([YT, Tw, Starvios], CalculadoraVeredito.Q1080p60, Arc, true, 30, new Version(31, 1));
        var pasta = GeradorPerfilObs.Gerar(plano, _obs);

        Assert.Contains("Encoder=obs_qsv11_av1", File.ReadAllText(Path.Combine(pasta, "basic.ini")));
        var multi = Ler(Path.Combine(pasta, "obs-multi-rtmp.json"));
        var video = multi["video_configs"]!.AsArray().Single()!;
        Assert.Equal("obs_qsv11_v2", (string?)video["encoder"]);
        Assert.All(multi["targets"]!.AsArray(), a => Assert.Equal((string?)video["id"], (string?)a!["video-config"]));
    }

    [Fact]
    public void Sem_YouTube_a_principal_vira_servico_personalizado_ou_Twitch()
    {
        var soStarvios = PlanejadorLive.Planejar([Starvios], CalculadoraVeredito.Q720p30, Gtx1650, false, 10, null);
        var pasta = GeradorPerfilObs.Gerar(soStarvios, _obs);
        var svc = Ler(Path.Combine(pasta, "service.json"));
        Assert.Equal("rtmp_custom", (string?)svc["type"]);
        Assert.Equal("rtmp://hls-eu1.starvios.com:1936/live", (string?)svc["settings"]!["server"]);
        Assert.False(File.Exists(Path.Combine(pasta, "obs-multi-rtmp.json")));   // uma plataforma: nem usa o plugin
    }

    [Fact]
    public void Perfil_que_ja_existia_vira_backup_e_outros_perfis_nao_sao_tocados()
    {
        var outro = Path.Combine(_obs, "basic", "profiles", "YouTube_FullHD");
        Directory.CreateDirectory(outro);
        File.WriteAllText(Path.Combine(outro, "basic.ini"), "perfil do canal");

        var plano = PlanejadorLive.Planejar([YT], CalculadoraVeredito.Q720p30, Gtx1650, false, 10, null);
        GeradorPerfilObs.Gerar(plano, _obs, new DateTime(2026, 12, 21, 10, 0, 0));
        GeradorPerfilObs.Gerar(plano, _obs, new DateTime(2026, 12, 21, 10, 5, 0));

        Assert.True(Directory.Exists(Path.Combine(_obs, "basic", "profiles", "WABEST_Live_Pronta.antes-20261221-100500")));
        Assert.Equal("perfil do canal", File.ReadAllText(Path.Combine(outro, "basic.ini")));
    }

    [Fact]
    public void Configurar_de_novo_mantem_a_conta_do_YouTube_so_quando_a_pessoa_quer()
    {
        PlanoLive Plano(bool conta) => PlanejadorLive.Planejar([new Destino(Plataforma.YouTube, conta ? "" : "yt", PelaConta: conta), Tw], CalculadoraVeredito.Q720p30, Gtx1650, false, 20, null);
        var pasta = GeradorPerfilObs.Gerar(Plano(true), _obs, new DateTime(2026, 12, 28, 10, 0, 0));
        Assert.False(GeradorPerfilObs.ContaYouTubeConectada(_obs));
        Assert.Equal("", (string?)Ler(Path.Combine(pasta, "service.json"))["settings"]!["key"]);
        Assert.Single(Ler(Path.Combine(pasta, "obs-multi-rtmp.json"))["targets"]!.AsArray());   // a Twitch continua pelo plugin

        // o que o OBS grava quando a pessoa conecta a conta
        var ini = Path.Combine(pasta, "basic.ini");
        File.AppendAllLines(ini, ["[Auth]", "Type=YouTube - RTMPS", "", "[YouTube]", "ChannelName=Canal", "[YouTube - RTMPS]", "RefreshToken=LOGIN", "[Outra]", "X=1"]);
        Assert.True(GeradorPerfilObs.ContaYouTubeConectada(_obs));

        GeradorPerfilObs.Gerar(Plano(true), _obs, new DateTime(2026, 12, 28, 10, 5, 0));
        var novo = File.ReadAllLines(ini);
        Assert.Contains("Type=YouTube - RTMPS", novo);
        Assert.Contains("RefreshToken=LOGIN", novo);
        Assert.DoesNotContain("X=1", novo);
        Assert.Single(novo, l => l == "[Video]");

        GeradorPerfilObs.Gerar(Plano(false), _obs, new DateTime(2026, 12, 28, 10, 10, 0));
        Assert.DoesNotContain("RefreshToken", File.ReadAllText(ini));
        Assert.False(GeradorPerfilObs.ContaYouTubeConectada(_obs));
    }

    [Fact]
    public void Voltar_devolve_o_perfil_e_as_cenas_de_antes_mesmo_configurando_duas_vezes()
    {
        var ini = Path.Combine(_obs, "user.ini");
        Directory.CreateDirectory(Path.Combine(_obs, "basic", "profiles", "Sem_nome"));
        File.WriteAllLines(ini, ["[Basic]", "Profile=Sem nome", "ProfileDir=Sem_nome", "SceneCollection=Sem nome", "SceneCollectionFile=Sem_nome", "[Outra]", "A=1"]);
        Assert.Null(GeradorPerfilObs.PerfilAnterior(_obs));

        GeradorPerfilObs.Ativar(_obs, new DateTime(2026, 12, 22, 11, 0, 0));
        GeradorPerfilObs.Ativar(_obs, new DateTime(2026, 12, 22, 11, 5, 0), ativarCenas: true);
        Assert.Equal("Sem nome", GeradorPerfilObs.PerfilAnterior(_obs));

        Assert.Equal("Sem nome", GeradorPerfilObs.VoltarAoAnterior(_obs));
        Assert.Equal(["[Basic]", "Profile=Sem nome", "ProfileDir=Sem_nome", "SceneCollection=Sem nome", "SceneCollectionFile=Sem_nome", "[Outra]", "A=1"], File.ReadAllLines(ini));
        Assert.Null(GeradorPerfilObs.PerfilAnterior(_obs));
    }

    [Fact]
    public void Plugin_multi_rtmp_e_achado_nos_dois_lugares()
    {
        Assert.False(LeitorComputador.TemPluginMultiRtmp(_obs, _obs));
        var dir = Path.Combine(_obs, "obs-plugins", "64bit"); Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "obs-multi-rtmp.dll"), "");
        Assert.True(LeitorComputador.TemPluginMultiRtmp(_obs, "Z:/nada"));
    }

    [Fact]
    public void Ativar_troca_so_o_perfil_no_user_ini_e_guarda_copia()
    {
        var ini = Path.Combine(_obs, "user.ini");
        File.WriteAllLines(ini, ["[General]", "Pre19Defaults=false", "", "[Basic]", "Profile=YouTube FullHD", "ProfileDir=YouTube_FullHD", "SceneCollection=X", "", "[Outra]", "A=1"]);

        GeradorPerfilObs.Ativar(_obs, new DateTime(2026, 12, 21, 11, 0, 0));

        var linhas = File.ReadAllLines(ini);
        Assert.Contains("Profile=WABEST Live Pronta", linhas);
        Assert.Contains("ProfileDir=WABEST_Live_Pronta", linhas);
        Assert.Contains("SceneCollection=X", linhas);
        Assert.Contains("A=1", linhas);
        Assert.True(File.Exists(ini + ".antes-wabest-20261221-110000"));
    }

    [Fact]
    public void DefinirIni_cria_secao_e_chave_quando_faltam()
    {
        var l = new List<string> { "[General]", "X=1" };
        GeradorPerfilObs.DefinirIni(l, "Basic", "Profile", "P");
        Assert.Equal(["[General]", "X=1", "[Basic]", "Profile=P"], l);
    }
}
