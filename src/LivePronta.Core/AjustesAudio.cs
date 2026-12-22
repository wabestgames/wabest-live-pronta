using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace LivePronta.Core;

/// <summary>Como está um dispositivo nos ajustes que atrapalham a live.</summary>
public sealed record EstadoAjustes(int TaxaHz, bool Exclusivo, bool? Escutando);

/// <summary>
/// Ajustes de primeira vez do headset, os mesmos de Configurações de som > Propriedades:
/// formato em 48.000 Hz, modo exclusivo desligado e, no microfone, "Escutar este dispositivo" desligado.
/// Regra do Preparar Live: só mexe no que estiver diferente.
/// </summary>
public static class RegrasAjustes
{
    public const int TaxaLive = 48000;

    /// <summary>O que precisa mudar, em português, para mostrar antes de aplicar. Vazio = já está tudo certo.</summary>
    public static IReadOnlyList<string> Mudancas(string qual, EstadoAjustes e)
    {
        var lista = new List<string>();
        if (e.TaxaHz > 0 && e.TaxaHz != TaxaLive) lista.Add(string.Create(Formato.PtBr, $"{qual} em 48.000 Hz (hoje está em {e.TaxaHz:N0} Hz)"));
        if (e.Exclusivo) lista.Add($"{qual} sem modo exclusivo");
        if (e.Escutando == true) lista.Add($"{qual} sem \"Escutar este dispositivo\" (evita ouvir a própria voz)");
        return lista;
    }
}

/// <summary>
/// Lê e muda os ajustes pela interface IPolicyConfig do Windows (a mesma do painel de som; não precisa de administrador).
/// Também lê e define o dispositivo padrão. Nada aqui roda nos testes automáticos.
/// </summary>
[SupportedOSPlatform("windows")]
public static class AjustesAudio
{
    private static readonly Guid Exclusivo = new("b3f8fa53-0004-438e-9003-51a46e139bfc");   // pid 3 = permitir, 4 = prioridade
    private static readonly Guid Escuta = new("24dbb0fc-9311-4b3d-9cf0-18ff155639d4");      // pid 1 = "Escutar este dispositivo"

    public static EstadoAjustes Ler(DispositivoAudio d) => new(
        Taxa(d.Id),
        LerPropriedade(d.Id, Exclusivo, 3) != 0 || LerPropriedade(d.Id, Exclusivo, 4) != 0,   // sem valor = padrão do Windows = ligado
        d.Tipo == TipoAudio.Entrada ? LerPropriedade(d.Id, Escuta, 1) == 1 : null);

    /// <summary>Aplica só o que estiver diferente e devolve o que mudou.</summary>
    public static IReadOnlyList<string> Aplicar(DispositivoAudio d, string qual)
    {
        var antes = Ler(d);
        var mudou = RegrasAjustes.Mudancas(qual, antes);
        if (antes.TaxaHz > 0 && antes.TaxaHz != RegrasAjustes.TaxaLive)
            Checar(PorTaxa(d.Id, RegrasAjustes.TaxaLive), $"{qual}: o Windows recusou 48.000 Hz");
        if (antes.Exclusivo)
        {
            Checar(GravarPropriedade(d.Id, Exclusivo, 3, VtUi4, 0), $"{qual}: não consegui desligar o modo exclusivo");
            Checar(GravarPropriedade(d.Id, Exclusivo, 4, VtUi4, 0), $"{qual}: não consegui desligar o modo exclusivo");
        }
        if (antes.Escutando == true)
            Checar(GravarPropriedade(d.Id, Escuta, 1, VtBool, 0), $"{qual}: não consegui desligar o \"Escutar\"");
        return mudou;
    }

    /// <summary>Põe o dispositivo como padrão do Windows nos três papéis (console, multimídia, comunicações).</summary>
    public static void DefinirPadrao(DispositivoAudio d)
    {
        var pc = (IPolicyConfig)new CPolicyConfigClient();
        for (var papel = 0; papel < 3; papel++) Checar(pc.SetDefaultEndpoint(d.Id, papel), "o Windows recusou trocar o dispositivo padrão");
    }

    /// <summary>Id do dispositivo padrão de saída ou de entrada, ou null.</summary>
    public static string? IdPadrao(TipoAudio tipo)
    {
        try
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            if (en.GetDefaultAudioEndpoint(tipo == TipoAudio.Saida ? 0 : 1, 0, out var disp) != 0 || disp is null) return null;
            return disp.GetId(out var id) == 0 ? id : null;
        }
        catch (COMException) { return null; }
    }

    // ---------- interop ----------
    private const short VtUi4 = 19, VtBool = 11;

    private static void Checar(int hr, string msg) { if (hr != 0) throw new InvalidOperationException($"{msg} (erro 0x{hr:X8})."); }

    private static int Taxa(string id)
    {
        var pc = (IPolicyConfig)new CPolicyConfigClient();
        if (pc.GetDeviceFormat(id, 0, out var f) != 0 || f == IntPtr.Zero) return -1;
        try { return Marshal.ReadInt32(f, 4); } finally { Marshal.FreeCoTaskMem(f); }
    }

    private static int PorTaxa(string id, int hz)
    {
        var pc = (IPolicyConfig)new CPolicyConfigClient();
        var hr = pc.GetDeviceFormat(id, 0, out var d); if (hr != 0) return hr;
        hr = pc.GetMixFormat(id, out var m); if (hr != 0) { Marshal.FreeCoTaskMem(d); return hr; }
        try { MudarTaxa(d, hz); MudarTaxa(m, hz); return pc.SetDeviceFormat(id, d, m); }
        finally { Marshal.FreeCoTaskMem(d); Marshal.FreeCoTaskMem(m); }
    }

    // WAVEFORMATEX: nSamplesPerSec no byte 4, nAvgBytesPerSec no 8, nBlockAlign no 12
    private static void MudarTaxa(IntPtr f, int hz) { int ba = Marshal.ReadInt16(f, 12); Marshal.WriteInt32(f, 4, hz); Marshal.WriteInt32(f, 8, hz * ba); }

    private static IntPtr Chave(Guid g, int pid)
    {
        var k = Marshal.AllocHGlobal(20);
        Marshal.Copy(g.ToByteArray(), 0, k, 16); Marshal.WriteInt32(k, 16, pid);
        return k;
    }

    /// <summary>Valor UI4 ou BOOL de uma propriedade; -1 = erro, -2 = outro tipo, -3 = sem valor gravado (vale o padrão do Windows).</summary>
    private static long LerPropriedade(string id, Guid g, int pid)
    {
        IntPtr k = Chave(g, pid), v = Marshal.AllocHGlobal(24);
        for (var i = 0; i < 24; i++) Marshal.WriteByte(v, i, 0);
        try
        {
            var pc = (IPolicyConfig)new CPolicyConfigClient();
            if (pc.GetPropertyValue(id, 0, k, v) != 0) return -1;
            var vt = Marshal.ReadInt16(v);
            long r = vt == VtUi4 ? Marshal.ReadInt32(v, 8) : vt == VtBool ? (Marshal.ReadInt16(v, 8) != 0 ? 1 : 0) : vt == 0 ? -3 : -2;
            PropVariantClear(v);
            return r;
        }
        finally { Marshal.FreeHGlobal(k); Marshal.FreeHGlobal(v); }
    }

    private static int GravarPropriedade(string id, Guid g, int pid, short vt, int valor)
    {
        IntPtr k = Chave(g, pid), v = Marshal.AllocHGlobal(24);
        for (var i = 0; i < 24; i++) Marshal.WriteByte(v, i, 0);
        Marshal.WriteInt16(v, vt);
        if (vt == VtBool) Marshal.WriteInt16(v, 8, (short)(valor != 0 ? -1 : 0)); else Marshal.WriteInt32(v, 8, valor);
        try { return ((IPolicyConfig)new CPolicyConfigClient()).SetPropertyValue(id, 0, k, v); }
        finally { Marshal.FreeHGlobal(k); Marshal.FreeHGlobal(v); }
    }

    [DllImport("ole32.dll")] private static extern int PropVariantClear(IntPtr p);

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr f);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out IntPtr f);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpoint, IntPtr mix);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, IntPtr a, IntPtr b);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr a);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr m);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fx, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, int fx, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
    }
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] private class CPolicyConfigClient { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, out IntPtr iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator { }
}
