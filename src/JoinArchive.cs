namespace RabbitSteel.ShopReroll;

internal static class JoinArchive {
    // Archive both generations on upgrade. Never overwrite or truncate a log.
    public static StreamWriter Start(string directory) {
        Directory.CreateDirectory(directory);
        foreach (var name in new[]{"Join.previous.log","Join.log"}) {
            var path=Path.Combine(directory,name);
            if (!File.Exists(path)) continue;
            var stamp=File.GetLastWriteTimeUtc(path).ToString("yyyyMMdd-HHmmss-fff");
            var archive=Path.Combine(directory,$"Join-{stamp}Z.log");
            for(int suffix=1;File.Exists(archive);suffix++)
                archive=Path.Combine(directory,$"Join-{stamp}Z-{suffix}.log");
            File.Move(path,archive);
        }
        return new StreamWriter(new FileStream(Path.Combine(directory,"Join.log"),
            FileMode.CreateNew,FileAccess.Write,FileShare.Read)){AutoFlush=true};
    }
}
