using System.Text;
using LibHac.Common;
using LibHac.Common.Keys;
using LibHac.Fs;
using LibHac.Fs.Fsa;
using LibHac.FsSystem;
using LibHac.Ncm;
using LibHac.Spl;
using LibHac.Tools.Es;
using LibHac.Tools.Fs;
using LibHac.Tools.FsSystem;
using LibHac.Tools.FsSystem.NcaUtils;
using LibHac.Tools.Ncm;
using Path = System.IO.Path;

namespace PokeOmniverse.SwitchBridge;

/// <summary>Lo que se sabe de una NSP/XCI leyendo su interior (no su nombre).</summary>
public sealed class ContentInfo
{
    public string Path { get; set; } = "";
    public string TitleId { get; set; } = "";
    /// <summary>Application, Patch o AddOnContent.</summary>
    public string Type { get; set; } = "";
    /// <summary>Title ID del juego base al que pertenece (igual que TitleId si es el juego).</summary>
    public string ApplicationId { get; set; } = "";
    public uint Version { get; set; }
    /// <summary>Versión visible ("1.3.2"), sacada de control.nacp.</summary>
    public string? DisplayVersion { get; set; }
    /// <summary>Nombre del juego en español (o inglés) según control.nacp.</summary>
    public string? Name { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Identifica NSP y XCI por su contenido: el Title ID, el tipo (juego, actualización o DLC)
/// y la versión salen del CNMT; la versión visible y el nombre, del control.nacp.
/// </summary>
public static class ContentIdentifier
{
    public static List<ContentInfo> IdentifyAll(IEnumerable<string> paths, string keysPath, Action<string>? log = null)
    {
        var keys = KeySet.CreateDefaultKeySet();
        ExternalKeyReader.ReadKeyFile(keys, filename: keysPath);
        var list = new List<ContentInfo>();
        foreach (var path in paths)
        {
            log?.Invoke($"Identificando {Path.GetFileName(path)}...");
            list.AddRange(Identify(path, keys));
        }
        return list;
    }

    /// <summary>Una XCI puede traer juego y actualización juntos: por eso devuelve una lista.</summary>
    public static List<ContentInfo> Identify(string path, KeySet keys)
    {
        var owned = new List<IDisposable>();
        try
        {
            var fs = OpenContainer(path, keys, owned);
            ImportTickets(fs, keys);

            var ncas = new Dictionary<string, Nca>(StringComparer.OrdinalIgnoreCase);
            var metas = new List<Nca>();
            foreach (var entry in fs.EnumerateEntries("/", "*.nca"))
            {
                var file = new UniqueRef<IFile>();
                fs.OpenFile(ref file.Ref, entry.FullPath.ToU8Span(), OpenMode.Read).ThrowIfFailure();
                var storage = file.Release().AsStorage();
                owned.Add(storage);
                var nca = new Nca(keys, storage);
                string id = entry.Name.Split('.')[0];
                ncas[id] = nca;
                if (nca.Header.ContentType == NcaContentType.Meta) metas.Add(nca);
            }

            var results = new List<ContentInfo>();
            foreach (var meta in metas)
            {
                var cnmt = ReadCnmt(meta);
                if (cnmt == null) continue;
                var info = new ContentInfo
                {
                    Path = path,
                    TitleId = cnmt.TitleId.ToString("X16"),
                    Type = cnmt.Type.ToString(),
                    Version = cnmt.TitleVersion.Version,
                    ApplicationId = (cnmt.Type switch
                    {
                        ContentMetaType.Patch or ContentMetaType.AddOnContent => cnmt.ApplicationTitleId,
                        _ => cnmt.TitleId
                    }).ToString("X16"),
                };

                var controlEntry = cnmt.ContentEntries.FirstOrDefault(e => e.Type == LibHac.Ncm.ContentType.Control);
                if (controlEntry != null)
                {
                    string ncaId = Convert.ToHexString(controlEntry.NcaId).ToLowerInvariant();
                    if (ncas.TryGetValue(ncaId, out var control))
                        ReadNacp(control, info);
                }
                results.Add(info);
            }

            if (results.Count == 0)
                results.Add(new ContentInfo { Path = path, Error = "No tiene metadatos (CNMT) legibles." });
            return results;
        }
        catch (Exception ex)
        {
            return new List<ContentInfo> { new() { Path = path, Error = ex.Message } };
        }
        finally
        {
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                try { owned[i].Dispose(); } catch { }
            }
        }
    }

    private static IFileSystem OpenContainer(string path, KeySet keys, List<IDisposable> owned)
    {
        var storage = new LocalStorage(path, FileAccess.Read);
        owned.Add(storage);
        if (Path.GetExtension(path).Equals(".xci", StringComparison.OrdinalIgnoreCase))
        {
            var xci = new Xci(keys, storage);
            var secure = xci.OpenPartition(XciPartitionType.Secure);
            owned.Add(secure);
            return secure;
        }
        var pfs = new PartitionFileSystem();
        pfs.Initialize(storage).ThrowIfFailure();
        owned.Add(pfs);
        return pfs;
    }

    private static void ImportTickets(IFileSystem fs, KeySet keys)
    {
        foreach (var entry in fs.EnumerateEntries("/", "*.tik"))
        {
            try
            {
                using var tik = new UniqueRef<IFile>();
                fs.OpenFile(ref tik.Ref, entry.FullPath.ToU8Span(), OpenMode.Read).ThrowIfFailure();
                var ticket = new Ticket(new BinaryReader(tik.Get.AsStream()));
                var rightsId = new RightsId(ticket.RightsId);
                if (!keys.ExternalKeySet.Contains(rightsId))
                    keys.ExternalKeySet.Add(rightsId, new AccessKey(ticket.GetTitleKey(keys))).ThrowIfFailure();
            }
            catch
            {
                // Un ticket defectuoso solo impide leer el nombre/versión visible, no el Title ID.
            }
        }
    }

    private static Cnmt? ReadCnmt(Nca meta)
    {
        using var fs = meta.OpenFileSystem(0, IntegrityCheckLevel.None);
        foreach (var entry in fs.EnumerateEntries("/", "*.cnmt"))
        {
            using var file = new UniqueRef<IFile>();
            fs.OpenFile(ref file.Ref, entry.FullPath.ToU8Span(), OpenMode.Read).ThrowIfFailure();
            return new Cnmt(file.Get.AsStream());
        }
        return null;
    }

    private static void ReadNacp(Nca control, ContentInfo info)
    {
        try
        {
            using var fs = control.OpenFileSystem(NcaSectionType.Data, IntegrityCheckLevel.None);
            using var file = new UniqueRef<IFile>();
            fs.OpenFile(ref file.Ref, "/control.nacp".ToU8Span(), OpenMode.Read).ThrowIfFailure();
            using var ms = new MemoryStream();
            file.Get.AsStream().CopyTo(ms);
            byte[] nacp = ms.ToArray();
            if (nacp.Length < 0x3070) return;

            info.DisplayVersion = ReadString(nacp, 0x3060, 0x10);
            // 16 idiomas de 0x300 bytes (nombre 0x200 + editor 0x100). 6 = español de España, 0 = inglés.
            foreach (int lang in new[] { 6, 5, 0, 1 })
            {
                string name = ReadString(nacp, lang * 0x300, 0x200);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    info.Name = name;
                    break;
                }
            }
        }
        catch
        {
            // Sin título visible no pasa nada: el Title ID ya identifica el juego.
        }
    }

    private static string ReadString(byte[] data, int offset, int max)
    {
        int end = Array.IndexOf(data, (byte)0, offset, max);
        int len = (end < 0 ? offset + max : end) - offset;
        return Encoding.UTF8.GetString(data, offset, len).Trim();
    }
}
