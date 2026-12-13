using System.IO.Compression;
using System.Security.Cryptography;

namespace clipper.Services;

public sealed class VoiceModelStore(string? root = null, Func<CancellationToken, Task<byte[]>>? download = null,
    IAppLog? log = null)
{
    private const string Name = "vosk-model-small-ru-0.22";
    private const string ArchiveHash = "961D5FF98A17F4AA6DE69864D0AA71FA5BAC682301D2B5D17A3F24C5C99A46D4";
    private readonly string directory = root ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clipper", "Voice");
    public string Folder => Path.Combine(directory, Name);

    // From the pinned archive. Only sizes are checked synchronously on the UI thread.
    private static readonly (string Path, long Size, string Digest)[] Files =
    [
        ("graph/phones/word_boundary.int", 2166, "23081404FE1CC7338C013A4BEEC133637147D60472C06AB64FF88EE3D028A7B5"),
        ("graph/Gr.fst", 32288259, "189B4F67C69EB34B9D8B47B12F184665E5445667CA5264579B61C6B9EB2CEF1E"),
        ("graph/HCLr.fst", 32993810, "0B096F4676F306AA3E60D2244EF1E24C5C699B8794ACF3C3946B59BCC9DCA831"),
        ("graph/disambig_tid.int", 25, "C3AF3DBC5EB301C4B282480D785C04B1642A8DB83210A12332E9790E50146FD2"),
        ("am/final.mdl", 15862383, "36D67B53DC90D96EA48097F9E17E7C5937689AD76CB8BED25091317BBAF25919"),
        ("conf/model.conf", 289, "DD7178DA0E99FDBE489816C1E9702C3DAA28E02ACCACC2993E0BECB7AF33B80C"),
        ("conf/mfcc.conf", 131, "1E2228006D01D805AD1C267FEE9F79709CA87AC51BD82B0E3F5C69BA543F0FC4"),
        ("ivector/final.dubm", 168048, "7DFFE22BD992D7274FBA925632BDED4756D82DFD9B962D3C703110251FDF35B8"),
        ("ivector/global_cmvn.stats", 1077, "C600CBF4ACFBFAC99D587040D48DC31129CD635B112FF15BFA2E9D3B0CECE1F8"),
        ("ivector/final.ie", 9927287, "94F2558D00FE199AC01409281352EB16707EC075BAAF9CC0D7B53011583CFA0E"),
        ("ivector/final.mat", 44975, "956577D396B636FE359B4321F10DF5ED6A76BDFDEC366B4A2B7D3242E524F04F"),
        ("ivector/splice.conf", 35, "9F0C5F7C82D18EAF25D8BCE470EFA9F7741F88411FE428774BC0A9BB69A24756"),
        ("ivector/online_cmvn.conf", 95, "A2F3571754B64297CB7EFB2E7CA3DF61995C5A45FCBB97188F90613552BB2DFE"),
    ];

    public bool Installed => Files.All(entry => new FileInfo(Path.Combine(Folder, entry.Path)) is
        { Exists: true } file && file.Length == entry.Size);

    private static async Task<bool> IsValidAsync(string folder, CancellationToken token)
    {
        foreach (var entry in Files)
        {
            token.ThrowIfCancellationRequested();
            var file = new FileInfo(Path.Combine(folder, entry.Path));
            if (!file.Exists || file.Length != entry.Size) return false;
            using var stream = file.OpenRead();
            if (Convert.ToHexString(await SHA256.HashDataAsync(stream, token)) != entry.Digest) return false;
        }
        return true;
    }

    private static async Task<byte[]> DownloadAsync(CancellationToken token)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 64 * 1024 * 1024 };
        return await http.GetByteArrayAsync($"https://alphacephei.com/vosk/models/{Name}.zip", token);
    }

    public async Task EnsureAsync(CancellationToken token)
    {
        if (await IsValidAsync(Folder, token)) return;
        Directory.CreateDirectory(directory);
        string temp = Path.Combine(directory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var zip = await (download ?? DownloadAsync)(token);
            if (Convert.ToHexString(SHA256.HashData(zip)) != ArchiveHash)
                throw new InvalidDataException("Проверка модели не пройдена.");
            ZipFile.ExtractToDirectory(new MemoryStream(zip), temp);
            string staged = Path.Combine(temp, Name);
            if (!await IsValidAsync(staged, token)) throw new InvalidDataException("Модель повреждена.");
            token.ThrowIfCancellationRequested();
            string? backup = null;
            if (Directory.Exists(Folder))
            {
                backup = Folder + "." + Guid.NewGuid().ToString("N") + ".bak";
                Directory.Move(Folder, backup);
            }
            try { Directory.Move(staged, Folder); }
            catch
            {
                if (backup != null && !Directory.Exists(Folder)) Directory.Move(backup, Folder);
                throw;
            }
            log?.Write(backup == null ? AppEvent.VoiceModelInstalled : AppEvent.VoiceModelRepaired);
        }
        finally { Directory.Delete(temp, true); }
    }
}
