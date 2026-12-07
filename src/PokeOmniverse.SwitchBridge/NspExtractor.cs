using LibHac.Common;
using LibHac.Common.Keys;
using LibHac.Fs;
using LibHac.Fs.Fsa;
using LibHac.FsSystem;
using LibHac.Spl;
using LibHac.Tools.Es;
using LibHac.Tools.Fs;
using LibHac.Tools.FsSystem;
using LibHac.Tools.FsSystem.NcaUtils;
using Path = System.IO.Path;

namespace PokeOmniverse.SwitchBridge;

/// <summary>
/// Abre una NSP con las claves del usuario y copia a disco solo lo que hace falta:
/// el exefs completo (pocos MB) y las rutas del romfs que pide pkNX.
/// Así no hay que volcar los 10 GB de romfs de Espada/Escudo.
/// </summary>
public static class NspExtractor
{
    public static string ReadTitleId(string nspPath, string keysPath)
    {
        using var session = Open(nspPath, keysPath);
        return session.TitleId;
    }

    /// <param name="romfsPaths">Rutas relativas (archivo o carpeta) dentro del romfs.</param>
    public static int Extract(string nspPath, string? updatePath, string keysPath, IEnumerable<string> romfsPaths, string outDir, Action<string>? log = null)
    {
        using var session = Open(nspPath, keysPath, updatePath);
        string romfsOut = Path.Combine(outDir, "romfs");
        string exefsOut = Path.Combine(outDir, "exefs");
        Directory.CreateDirectory(romfsOut);
        Directory.CreateDirectory(exefsOut);

        int copied = 0;
        foreach (var entry in session.ExeFs.EnumerateEntries("/", "*"))
        {
            if (entry.Type != DirectoryEntryType.File) continue;
            CopyFile(session.ExeFs, entry.FullPath, Path.Combine(exefsOut, entry.Name));
            copied++;
        }

        foreach (string rel in romfsPaths.Select(p => p.Replace('\\', '/').Trim('/')).Distinct())
        {
            string src = "/" + rel;
            string dst = Path.Combine(romfsOut, rel.Replace('/', Path.DirectorySeparatorChar));
            if (IsDirectory(session.RomFs, src))
            {
                foreach (var entry in session.RomFs.EnumerateEntries(src, "*", SearchOptions.RecurseSubdirectories))
                {
                    if (entry.Type != DirectoryEntryType.File) continue;
                    string relFile = entry.FullPath[(src.Length + 1)..];
                    CopyFile(session.RomFs, entry.FullPath, Path.Combine(dst, relFile.Replace('/', Path.DirectorySeparatorChar)));
                    copied++;
                }
            }
            else if (IsFile(session.RomFs, src))
            {
                CopyFile(session.RomFs, src, dst);
                copied++;
            }
            else
            {
                log?.Invoke($"Aviso: no existe en el romfs: {rel}");
            }
        }
        return copied;
    }

    private sealed class Session : IDisposable
    {
        public required string TitleId;
        public required IFileSystem RomFs;
        public required IFileSystem ExeFs;
        public required List<IDisposable> Owned;
        public void Dispose()
        {
            for (int i = Owned.Count - 1; i >= 0; i--) Owned[i].Dispose();
        }
    }

    /// <param name="updatePath">NSP de la actualización (opcional). Si se da, el romfs y el exefs son los de la versión actualizada.</param>
    private static Session Open(string nspPath, string keysPath, string? updatePath = null)
    {
        var keys = KeySet.CreateDefaultKeySet();
        ExternalKeyReader.ReadKeyFile(keys, filename: keysPath);
        var owned = new List<IDisposable>();
        try
        {
            var baseNca = OpenProgramNca(nspPath, keys, owned)
                ?? throw new InvalidDataException("La NSP no contiene el juego base (¿es una actualización o un DLC?).");
            ulong titleId = baseNca.Header.TitleId;

            IFileSystem romfs, exefs;
            if (updatePath is null)
            {
                romfs = baseNca.OpenFileSystem(NcaSectionType.Data, IntegrityCheckLevel.None);
                exefs = baseNca.OpenFileSystem(NcaSectionType.Code, IntegrityCheckLevel.None);
            }
            else
            {
                var patchNca = OpenProgramNca(updatePath, keys, owned)
                    ?? throw new InvalidDataException("La NSP de la actualización no contiene un programa.");
                if ((patchNca.Header.TitleId & ~0xFFFUL) != titleId)
                    throw new InvalidDataException($"La actualización ({patchNca.Header.TitleId:X16}) no es de este juego ({titleId:X16}).");
                romfs = baseNca.OpenFileSystemWithPatch(patchNca, NcaSectionType.Data, IntegrityCheckLevel.None);
                exefs = patchNca.OpenFileSystem(NcaSectionType.Code, IntegrityCheckLevel.None);
            }
            owned.Add(romfs);
            owned.Add(exefs);
            return new Session { TitleId = titleId.ToString("X16"), RomFs = romfs, ExeFs = exefs, Owned = owned };
        }
        catch
        {
            for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
            throw;
        }
    }

    /// <summary>Abre una NSP, añade sus tickets a las claves y devuelve su NCA de programa.</summary>
    private static Nca? OpenProgramNca(string nspPath, KeySet keys, List<IDisposable> owned)
    {
        var storage = new LocalStorage(nspPath, FileAccess.Read);
        owned.Add(storage);
        var pfs = new PartitionFileSystem();
        pfs.Initialize(storage).ThrowIfFailure();
        owned.Add(pfs);

        foreach (var entry in pfs.EnumerateEntries("/", "*.tik"))
        {
            using var tik = new UniqueRef<IFile>();
            pfs.OpenFile(ref tik.Ref, entry.FullPath.ToU8Span(), OpenMode.Read).ThrowIfFailure();
            var ticket = new Ticket(new BinaryReader(tik.Get.AsStream()));
            var rightsId = new RightsId(ticket.RightsId);
            if (!keys.ExternalKeySet.Contains(rightsId))
                keys.ExternalKeySet.Add(rightsId, new AccessKey(ticket.GetTitleKey(keys))).ThrowIfFailure();
        }

        foreach (var entry in pfs.EnumerateEntries("/", "*.nca"))
        {
            var file = new UniqueRef<IFile>();
            pfs.OpenFile(ref file.Ref, entry.FullPath.ToU8Span(), OpenMode.Read).ThrowIfFailure();
            var nca = new Nca(keys, file.Release().AsStorage());
            if (nca.Header.ContentType == NcaContentType.Program) return nca;
        }
        return null;
    }

    private static bool IsDirectory(IFileSystem fs, string path)
        => fs.GetEntryType(out var type, path.ToU8Span()).IsSuccess() && type == DirectoryEntryType.Directory;

    private static bool IsFile(IFileSystem fs, string path)
        => fs.GetEntryType(out var type, path.ToU8Span()).IsSuccess() && type == DirectoryEntryType.File;

    private static void CopyFile(IFileSystem fs, string src, string dst)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        using var file = new UniqueRef<IFile>();
        fs.OpenFile(ref file.Ref, src.ToU8Span(), OpenMode.Read).ThrowIfFailure();
        using var input = file.Get.AsStream();
        using var output = File.Create(dst);
        input.CopyTo(output);
    }
}
