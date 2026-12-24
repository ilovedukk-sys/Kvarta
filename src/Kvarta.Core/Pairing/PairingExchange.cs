using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Kvarta.Core.Pairing
{
    /// <summary>One conversation with the computer: a line of JSON in, "ok" or "wrong" out.</summary>
    public sealed class PairingExchange
    {
        private const int MaxMessage = 8 * 1024;
        private const int MaxAttempts = 5;

        private readonly string _code;
        private int _attempts;

        public PairingExchange(string code)
        {
            _code = code;
        }

        /// <summary>After several wrong codes the phone must show a new one.</summary>
        public bool IsLocked
        {
            get { return _attempts >= MaxAttempts; }
        }

        public async Task<PairingData> HandleAsync(Stream input, Stream output)
        {
            var line = await ReadLineAsync(input).ConfigureAwait(false);
            PairingData result = null;
            if (line != null && !IsLocked)
            {
                var text = await Task.Run(() => PairingBox.Open(line, _code)).ConfigureAwait(false);
                result = PairingData.Parse(text);
                if (result == null) _attempts++;
            }
            var answer = Encoding.UTF8.GetBytes(result == null ? "wrong\n" : "ok\n");
            await output.WriteAsync(answer, 0, answer.Length).ConfigureAwait(false);
            await output.FlushAsync().ConfigureAwait(false);
            return result;
        }

        private static async Task<string> ReadLineAsync(Stream input)
        {
            var buffer = new byte[MaxMessage];
            var length = 0;
            while (length < buffer.Length)
            {
                var read = await input.ReadAsync(buffer, length, buffer.Length - length).ConfigureAwait(false);
                if (read <= 0) return null;
                for (var i = length; i < length + read; i++)
                {
                    if (buffer[i] == '\n') return Encoding.UTF8.GetString(buffer, 0, i);
                }
                length += read;
            }
            return null;
        }
    }
}
