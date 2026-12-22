using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LivePronta.Core;

/// <summary>Ids dos dispositivos que o OBS vai ouvir. "default" = segue o padrão do Windows.</summary>
public sealed record AudioCenas(string IdSaida, string IdMicrofone)
{
    public static readonly AudioCenas PadraoDoWindows = new("default", "default");

    public static AudioCenas De(OpcaoAudio? o) =>
        o is null || o.AudioDoComputador ? PadraoDoWindows : new(o.Saida.Id, o.Entrada?.Id ?? "default");
}

/// <summary>
/// Escreve uma coleção de cenas NOVA ("WABEST Live Pronta"), simples e sem identidade visual de canal nenhum:
/// Jogo (captura de jogo em tela cheia), Tela inteira (captura de tela) e Já volto (fundo + texto).
/// O áudio do PC e o microfone entram como fontes globais do OBS, apontando para o áudio escolhido.
/// Nunca altera outras coleções; se a do programa já existir, a anterior vira backup.
/// </summary>
public static class GeradorCenasObs
{
    public const string NomeColecao = "WABEST Live Pronta";
    public const string ArquivoColecao = "WABEST_Live_Pronta.json";
    public const string FonteSom = "Áudio do PC", FonteMic = "Microfone";
    public static readonly string[] Cenas = ["Jogo", "Tela inteira", "Já volto"];

    // cor do OBS em ABGR: marinho (3, 28, 53)
    private const uint CorFundo = 0xFF351C03, CorTexto = 0xFFFFFFFF;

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

    public static string Gerar(string pastaObs, int largura, int altura, AudioCenas audio, DateTime? agora = null)
    {
        var pasta = Path.Combine(pastaObs, "basic", "scenes");
        Directory.CreateDirectory(pasta);
        var arquivo = Path.Combine(pasta, ArquivoColecao);
        if (File.Exists(arquivo)) File.Move(arquivo, $"{arquivo}.antes-{(agora ?? DateTime.Now):yyyyMMdd-HHmmss}");
        File.WriteAllText(arquivo, Colecao(largura, altura, audio).ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return arquivo;
    }

    internal static JsonObject Colecao(int w, int h, AudioCenas audio)
    {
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
        JsonObject Item(JsonObject fonte, int id, bool encaixar, bool centro = false) => new()
        {
            ["name"] = (string?)fonte["name"], ["source_uuid"] = (string?)fonte["uuid"], ["id"] = id,
            ["visible"] = true, ["locked"] = false, ["rot"] = 0.0, ["group_item_backup"] = false,
            ["align"] = centro ? 0 : 5,   // 5 = canto superior esquerdo, 0 = centro
            ["pos"] = new JsonObject { ["x"] = centro ? w / 2.0 : 0.0, ["y"] = centro ? h / 2.0 : 0.0 },
            ["scale"] = new JsonObject { ["x"] = 1.0, ["y"] = 1.0 },
            ["bounds_type"] = encaixar ? 2 : 0,   // 2 = encaixar na tela sem esticar
            ["bounds_align"] = 0, ["bounds_crop"] = false,
            ["bounds"] = new JsonObject { ["x"] = encaixar ? w : 0.0, ["y"] = encaixar ? h : 0.0 },
            ["crop_left"] = 0, ["crop_top"] = 0, ["crop_right"] = 0, ["crop_bottom"] = 0,
            ["scale_filter"] = "disable", ["blend_method"] = "default", ["blend_type"] = "normal", ["private_settings"] = new JsonObject(),
        };
        JsonObject Cena(string nome, params JsonObject[] itens)
        {
            var arr = new JsonArray(); foreach (var i in itens) arr.Add(i);
            var c = Fonte(nome, "scene", "scene", new JsonObject { ["id_counter"] = itens.Length, ["custom_size"] = false, ["items"] = arr });
            fontes.Add(c);
            return c;
        }

        var jogo = Fonte("Captura de jogo", "game_capture", "game_capture",
            new JsonObject { ["capture_mode"] = "any_fullscreen", ["capture_cursor"] = false, ["allow_transparency"] = false, ["capture_audio"] = false });
        var tela = Fonte("Captura de tela", "monitor_capture", "monitor_capture", new JsonObject { ["capture_cursor"] = true });
        var fundo = Fonte("Fundo", "color_source", "color_source_v3", new JsonObject { ["color"] = CorFundo, ["width"] = w, ["height"] = h });
        var texto = Fonte("Texto Já volto", "text_gdiplus", "text_gdiplus_v3", new JsonObject
        {
            ["text"] = "Já volto!", ["color"] = CorTexto,
            ["font"] = new JsonObject { ["face"] = "Segoe UI", ["style"] = "Bold", ["size"] = h / 10, ["flags"] = 1 },
        });
        fontes.Add(jogo); fontes.Add(tela); fontes.Add(fundo); fontes.Add(texto);

        Cena(Cenas[0], Item(jogo, 1, encaixar: true));
        Cena(Cenas[1], Item(tela, 1, encaixar: true));
        Cena(Cenas[2], Item(fundo, 1, encaixar: false), Item(texto, 2, encaixar: false, centro: true));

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
            // fontes de áudio globais do OBS (aparecem no mixer em todas as cenas), na faixa 1 da live
            ["DesktopAudioDevice1"] = Fonte(FonteSom, "wasapi_output_capture", "wasapi_output_capture", new JsonObject { ["device_id"] = audio.IdSaida }, mixers: 255),
            ["AuxAudioDevice1"] = Fonte(FonteMic, "wasapi_input_capture", "wasapi_input_capture", new JsonObject { ["device_id"] = audio.IdMicrofone }, mixers: 255),
        };
    }
}
