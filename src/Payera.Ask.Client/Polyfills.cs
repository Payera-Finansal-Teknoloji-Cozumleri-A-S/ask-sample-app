// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.3
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

// .NET Standard 2.0 (.NET Framework 4.6.2+) derlemesi için, .NET 8'de çerçevede olan birkaç API'nin aynı adlı karşılığı.
// Böylece kütüphanenin kodu iki hedefte aynı kalır; .NET 8 derlemesinde bu dosyanın hiçbir parçası yoktur.
// Entegratör bu dosyayla uğraşmaz: hepsi internal'dır.

#if NETSTANDARD2_0

using System.Diagnostics;
using System.Text;

namespace System.Runtime.CompilerServices
{
    /// <summary>C# 9 <c>init</c> ve <c>record</c> için derleyicinin aradığı tür (.NET 5+ çerçevede tanımlı).</summary>
    internal static class IsExternalInit;
}

namespace Payera.Ask.Client
{
    /// <summary>Eski çerçevede olmayan örnek metotlarının karşılıkları.</summary>
    internal static class Compat
    {
        /// <summary>.NET 6 <c>Task.WaitAsync</c>: görevi süre ya da iptalle bekler; süre dolarsa <see cref="TimeoutException"/>.</summary>
        public static async Task<T> WaitAsync<T>(this Task<T> task, TimeSpan timeout, CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var delay = Task.Delay(timeout, linked.Token);
            var finished = await Task.WhenAny(task, delay).ConfigureAwait(false);
            if (finished == task)
            {
                linked.Cancel();
                return await task.ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException();
        }

        /// <summary>.NET 7 <c>StreamReader.ReadToEndAsync(CancellationToken)</c>; eski çerçevede iptal yok sayılır.</summary>
        public static Task<string> ReadToEndAsync(this StreamReader reader, CancellationToken cancellationToken) => reader.ReadToEndAsync();

        /// <summary>.NET 5 <c>Process.WaitForExitAsync</c>.</summary>
        public static Task WaitForExitAsync(this Process process, CancellationToken cancellationToken)
        {
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => done.TrySetResult(true);
            if (process.HasExited)
            {
                done.TrySetResult(true);
            }
            var registration = cancellationToken.Register(() => done.TrySetCanceled());
            return done.Task.ContinueWith(t => { registration.Dispose(); return t; }, TaskScheduler.Default).Unwrap();
        }

        /// <summary>.NET 5 <c>ProcessStartInfo.ArgumentList</c> yerine: argümanları Windows kurallarıyla tırnaklayıp birleştirir.</summary>
        public static void AddArguments(this ProcessStartInfo start, IEnumerable<string> arguments) =>
            start.Arguments = string.Join(" ", arguments.Select(Quote));

        private static string Quote(string argument)
        {
            if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '"']) < 0)
            {
                return argument;
            }
            var builder = new StringBuilder("\"");
            foreach (var c in argument)
            {
                builder.Append(c == '"' ? "\\\"" : c.ToString());
            }
            return builder.Append('"').ToString();
        }
    }
}

#endif
