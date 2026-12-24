using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LivePronta.Core;

/// <summary>Onde a câmera pequena fica na cena Gameplay.</summary>
public enum PosicaoCamera { CentroDeBaixo, CantoEsquerdo }

/// <summary>Ids dos dispositivos que o OBS vai ouvir. "default" = segue o padrão do Windows.</summary>
public sealed record AudioCenas(string IdSaida, string IdMicrofone)
{
    public static readonly AudioCenas PadraoDoWindows = new("default", "default");

    public static AudioCenas De(OpcaoAudio? o) =>
        o is null || o.AudioDoComputador ? PadraoDoWindows : new(o.Saida.Id, o.Entrada?.Id ?? "default");
}

/// <summary>
/// Escreve uma coleção de cenas NOVA ("WABEST Live Pronta") com o pack de overlays padrão, sem marca de canal nenhum:
/// Live iniciando, Bate-papo (câmera + chat), Gameplay (jogo + câmera pequena), Pausa e Live encerrada.
/// O áudio do PC é global. O microfone só entra no Bate-papo e no Gameplay: na abertura, na pausa e no fim ele não vai ao ar.
/// Nunca altera outras coleções; se a do programa já existir, a anterior vira backup.
/// </summary>
public static class GeradorCenasObs
{
    public const string NomeColecao = "WABEST Live Pronta";
    public const string ArquivoColecao = "WABEST_Live_Pronta.json";
    public const string FonteSom = "Áudio do PC", FonteMic = "Microfone";
    public const string FonteCamera = "Câmera", FonteChat = "Chat", FonteMoldura = "Moldura da câmera";
    public static readonly string[] Cenas = ["Live iniciando", "Bate-papo", "Gameplay", "Pausa", "Live encerrada"];

    public const string ImgInicio = "live-iniciando.png", ImgPapo = "bate-papo.png", ImgMolduraCentro = "moldura-camera-centro.png", ImgMolduraCanto = "moldura-camera-canto.png", ImgPausa = "pausa.png", ImgFim = "live-encerrada.png";
    public static readonly string[] Imagens = [ImgInicio, ImgPapo, ImgMolduraCentro, ImgMolduraCanto, ImgPausa, ImgFim];

    /// <summary>Onde as imagens ficam. O "v1" permite trocar a arte numa versão futura sem apagar a que a pessoa editou.</summary>
    public static string PastaImagens(string pastaObs) => Path.Combine(pastaObs, "wabest-live-pronta", "overlays-v1");

    // posições na tela de 1920x1080 (em outras resoluções, tudo é multiplicado)
    public static readonly Rectangle CameraPapo = new(80, 130, 1200, 675), FaixaPapo = new(80, 850, 1200, 110), PainelChat = new(1340, 130, 500, 830);
    public static Rectangle CameraJogo(PosicaoCamera p) => p == PosicaoCamera.CantoEsquerdo ? new(48, 807, 400, 225) : new(800, 872, 320, 180);
    public static string ImgMoldura(PosicaoCamera p) => p == PosicaoCamera.CantoEsquerdo ? ImgMolduraCanto : ImgMolduraCentro;
    public const int MargemMoldura = 12;

    // cor do OBS em ABGR
    private const uint CorTexto = 0xFFFFFFFF, CorDestaque = 0xFF48D0F8;

    /// <summary>
    /// A pessoa já montou cenas suas? (alguma outra coleção com uma cena que tenha fontes, ou mais de uma cena).
    /// Se sim, o padrão é NÃO trocar as cenas dela; se o OBS está novo/vazio, o padrão é usar as cenas prontas.
    /// </summary>
    public static bool TemCenasProprias(string pastaObs)
    {
        var pasta = Path.Combine(pastaObs, "basic", "scenes");
        if (!Directory.Exists(pasta)) return false;
        foreach (var arq in Directory.GetFiles(pasta, "*.json"))
        {
            if (Path.GetFileName(arq).Equals(ArquivoColecao, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (JsonNode.Parse(File.ReadAllText(arq))?["sources"] is not JsonArray fontes) continue;
                var cenas = fontes.Where(f => (string?)f?["id"] == "scene").ToList();
                if (cenas.Count > 1 || cenas.Any(c => c?["settings"]?["items"] is JsonArray { Count: > 0 })) return true;
            }
            catch (Exception e) when (e is JsonException or IOException) { }
        }
        return false;
    }

    public static string Gerar(string pastaObs, int largura, int altura, AudioCenas audio, DateTime? agora = null, PosicaoCamera camera = PosicaoCamera.CentroDeBaixo)
    {
        var pasta = Path.Combine(pastaObs, "basic", "scenes");
        Directory.CreateDirectory(pasta);
        var arquivo = Path.Combine(pasta, ArquivoColecao);
        if (File.Exists(arquivo)) File.Move(arquivo, $"{arquivo}.antes-{(agora ?? DateTime.Now):yyyyMMdd-HHmmss}");
        File.WriteAllText(arquivo, Colecao(largura, altura, audio, PastaImagens(pastaObs), camera).ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return arquivo;
    }

    /// <summary>A coleção inteira. Pública para o programa montar a prévia com as mesmas posições que vão para o OBS.</summary>
    public static JsonObject Colecao(int w, int h, AudioCenas audio, string pastaImagens, PosicaoCamera posicaoCamera = PosicaoCamera.CentroDeBaixo)
    {
        var k = h / 1080.0;
        var fontes = new JsonArray();
        JsonObject Fonte(string nome, string id, string versao, JsonObject settings, int mixers = 0)
        {
            var f = new JsonObject
            {
                ["name"] = nome, ["uuid"] = Guid.NewGuid().ToString(), ["id"] = id, ["versioned_id"] = versao, ["settings"] = settings,
                ["mixers"] = mixers, ["sync"] = 0, ["flags"] = 0, ["volume"] = 1.0, ["balance"] = 0.5, ["enabled"] = true, ["muted"] = false,
                ["monitoring_type"] = 0, ["private_settings"] = new JsonObject(),
            };
            return f;
        }
        // ajuste: 1 = esticar, 2 = caber sem cortar, 3 = preencher cortando a sobra
        JsonObject Item(JsonObject fonte, Rectangle r, int ajuste = 2, bool visivel = true) => new()
        {
            ["name"] = (string?)fonte["name"], ["source_uuid"] = (string?)fonte["uuid"],
            ["visible"] = visivel, ["locked"] = false, ["rot"] = 0.0, ["group_item_backup"] = false,
            ["align"] = 5,   // canto superior esquerdo
            ["pos"] = new JsonObject { ["x"] = r.X * k, ["y"] = r.Y * k },
            ["scale"] = new JsonObject { ["x"] = 1.0, ["y"] = 1.0 },
            ["bounds_type"] = ajuste, ["bounds_align"] = 0, ["bounds_crop"] = ajuste == 3,
            ["bounds"] = new JsonObject { ["x"] = r.Width * k, ["y"] = r.Height * k },
            ["crop_left"] = 0, ["crop_top"] = 0, ["crop_right"] = 0, ["crop_bottom"] = 0,
            ["scale_filter"] = "disable", ["blend_method"] = "default", ["blend_type"] = "normal", ["private_settings"] = new JsonObject(),
        };
        JsonObject Cena(string nome, params JsonObject[] itens)
        {
            var arr = new JsonArray(); var id = 0;
            foreach (var i in itens) { i["id"] = ++id; arr.Add(i); }
            var c = Fonte(nome, "scene", "scene", new JsonObject { ["id_counter"] = itens.Length, ["custom_size"] = false, ["items"] = arr });
            fontes.Add(c);
            return c;
        }

        JsonObject Nova(JsonObject f) { fontes.Add(f); return f; }
        JsonObject Imagem(string nome, string arquivo) => Nova(Fonte(nome, "image_source", "image_source",
            new JsonObject { ["file"] = Path.Combine(pastaImagens, arquivo).Replace('\\', '/'), ["unload"] = false }));
        JsonObject Texto(string nome, string texto, uint cor) => Nova(Fonte(nome, "text_gdiplus", "text_gdiplus_v3", new JsonObject
        {
            ["text"] = texto, ["color"] = cor, ["align"] = "center", ["valign"] = "center",
            ["font"] = new JsonObject { ["face"] = "Segoe UI", ["style"] = "Bold", ["size"] = (int)(120 * k), ["flags"] = 1 },
        }));

        var cheia = new Rectangle(0, 0, 1920, 1080);
        var jogo = Fonte("Captura de jogo", "game_capture", "game_capture",
            new JsonObject { ["capture_mode"] = "any_fullscreen", ["capture_cursor"] = false, ["allow_transparency"] = false, ["capture_audio"] = false });
        var tela = Fonte("Captura de tela", "monitor_capture", "monitor_capture", new JsonObject { ["capture_cursor"] = true });
        fontes.Add(jogo); fontes.Add(tela);
        // sem aparelho escolhido, a câmera fica vazia até a pessoa escolher a dela (dois cliques em Câmera)
        var camera = Nova(Fonte(FonteCamera, "dshow_input", "dshow_input", new JsonObject()));
        var areaChat = new Rectangle(PainelChat.X + 8, PainelChat.Y + 68, PainelChat.Width - 16, PainelChat.Height - 76);
        var chat = Nova(Fonte(FonteChat, "browser_source", "browser_source", new JsonObject
        {
            ["url"] = "", ["width"] = areaChat.Width, ["height"] = areaChat.Height, ["reroute_audio"] = false,
            ["css"] = "body { background-color: rgba(0, 0, 0, 0); margin: 0px auto; overflow: hidden; }",
        }));
        var mic = Nova(Fonte(FonteMic, "wasapi_input_capture", "wasapi_input_capture", new JsonObject { ["device_id"] = audio.IdMicrofone }, mixers: 255));
        var moldura = Imagem(FonteMoldura, ImgMoldura(posicaoCamera));
        var areaCamera = CameraJogo(posicaoCamera);

        void Aviso(string cena, string arquivo, string titulo, string mensagem) => Cena(cena,
            Item(Imagem($"Fundo {cena}", arquivo), cheia, 1),
            Item(Texto($"Título {cena}", titulo, CorTexto), new Rectangle(260, 490, 1400, 170)),
            Item(Texto($"Mensagem {cena}", mensagem, CorDestaque), new Rectangle(460, 730, 1000, 70)));

        Aviso(Cenas[0], ImgInicio, "LIVE INICIANDO", "Já já a gente começa!");
        Cena(Cenas[1],
            Item(Imagem($"Fundo {Cenas[1]}", ImgPapo), cheia, 1),
            Item(camera, CameraPapo, 3),
            Item(chat, areaChat),
            Item(Texto($"Mensagem {Cenas[1]}", "Bora trocar uma ideia!", CorTexto), new Rectangle(FaixaPapo.X + 40, FaixaPapo.Y + 15, FaixaPapo.Width - 70, FaixaPapo.Height - 30)),
            Item(mic, new Rectangle(), 0));
        Cena(Cenas[2],
            Item(tela, cheia, visivel: false),   // reserva: para jogos que a captura de jogo não pega
            Item(jogo, cheia),
            Item(camera, areaCamera, 3),
            Item(moldura, Rectangle.Inflate(areaCamera, MargemMoldura, MargemMoldura), 1),
            Item(mic, new Rectangle(), 0));
        Aviso(Cenas[3], ImgPausa, "PAUSA RÁPIDA", "Volto em alguns minutos!");
        Aviso(Cenas[4], ImgFim, "LIVE ENCERRADA", "Valeu pela companhia, até a próxima!");

        var ordem = new JsonArray(); foreach (var n in Cenas) ordem.Add(new JsonObject { ["name"] = n });
        return new JsonObject
        {
            ["name"] = NomeColecao,
            ["current_scene"] = Cenas[0], ["current_program_scene"] = Cenas[0],
            ["scene_order"] = ordem,
            ["sources"] = fontes,
            ["groups"] = new JsonArray(),
            ["transition_duration"] = 300,
            ["transitions"] = new JsonArray(),
            ["resolution"] = new JsonObject { ["x"] = w, ["y"] = h },
            // som do PC: fonte global do OBS (aparece no mixer em todas as cenas), na faixa 1 da live
            ["DesktopAudioDevice1"] = Fonte(FonteSom, "wasapi_output_capture", "wasapi_output_capture", new JsonObject { ["device_id"] = audio.IdSaida }, mixers: 255),
        };
    }
}
