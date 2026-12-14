using System;
using System.IO;

namespace S.Core.Balance
{
    public static class GameDataCatalog
    {
        public const string DefaultBalanceDirectory = "Assets/_Game/Resources/Balance";

        static readonly object Sync = new object();
        static Func<IGameDataCatalog> provider;
        static IGameDataCatalog current;

        public static IGameDataCatalog Current
        {
            get
            {
                if (current != null) return current;
                lock (Sync)
                {
                    if (current != null) return current;
                    current = provider != null ? provider() : LoadFromDirectory(DefaultBalanceDirectory);
                    return current;
                }
            }
        }

        public static void ConfigureProvider(Func<IGameDataCatalog> factory, bool reloadNow = true)
        {
            lock (Sync)
            {
                var next = reloadNow ? factory?.Invoke() : current;
                provider = factory;
                current = next;
            }
        }

        public static void UseDatabase(IGameDataCatalog catalog)
        {
            lock (Sync)
            {
                current = catalog ?? throw new ArgumentNullException(nameof(catalog));
            }
        }

        public static TsvBundle ReadDirectory(string directory) =>
            TsvBundle.Read(file => File.ReadAllText(Path.Combine(directory, file)));

        public static BalanceDatabase LoadFromDirectory(string directory) =>
            BalanceDatabase.FromBundle(ReadDirectory(directory));
    }
}
