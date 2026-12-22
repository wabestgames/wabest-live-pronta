using System.Globalization;

namespace LivePronta.Core;

/// <summary>Todo texto para a pessoa sai em português do Brasil, qualquer que seja o idioma do Windows (44.100 Hz, 2,4 GHz).</summary>
internal static class Formato
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
}
