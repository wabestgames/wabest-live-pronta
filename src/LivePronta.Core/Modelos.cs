namespace LivePronta.Core;

public enum TipoConexao { Desconhecida, Cabo, WiFi }

public enum Fabricante { Desconhecido, Nvidia, Intel, Amd }

/// <summary>Quanto o codificador de vídeo da placa atende ao plano.</summary>
public enum NivelCodificador { Nenhum, AbaixoDoMinimo, Minimo, Forte }

public sealed record InfoSistema(string Nome, string Versao, int Build, bool Is64Bits);

public sealed record InfoProcessador(string Nome, int Nucleos, int Threads);

public sealed record InfoPlacaVideo(
    string Nome,
    string? VersaoDriver,
    Fabricante Fabricante,
    string Codificador,
    NivelCodificador Nivel,
    bool CodificaAv1 = false);

public sealed record InfoObs(bool Instalado, Version? Versao, string? Pasta);

public sealed record InfoRede(
    TipoConexao Tipo,
    string? NomeAdaptador,
    double? BandaGHz,
    int? SinalPorcento);

public sealed record Diagnostico(
    InfoSistema Sistema,
    InfoProcessador Processador,
    double MemoriaGB,
    IReadOnlyList<InfoPlacaVideo> Placas,
    InfoObs Obs,
    InfoRede Rede,
    double? UploadMbps)
{
    /// <summary>A placa com o melhor codificador; é a que o OBS deve usar.</summary>
    public InfoPlacaVideo? MelhorPlaca => Placas
        .OrderByDescending(p => p.Nivel)
        .ThenByDescending(p => p.Fabricante switch
        {
            Fabricante.Nvidia => 3,
            Fabricante.Amd => 2,
            Fabricante.Intel => 1,
            _ => 0,
        })
        .FirstOrDefault();
}
