
using System;
using System.Threading;
using System.Threading.Tasks;
namespace SearchFileInFolder.Services
{
    public class SpinnerService : IDisposable
    {
        private readonly string _message;
        private readonly int _delay;
        private CancellationTokenSource? _cts;
        private Task? _spinnerTask;

        private readonly string[] _spinner = { "|", "/", "-", "\\" };
        private readonly ConsoleColor[] _colors =
        {
        ConsoleColor.Cyan,
        ConsoleColor.Green,
        ConsoleColor.Yellow,
        ConsoleColor.Magenta
    };

        public SpinnerService(string message = "Processing...", int delay = 100)
        {
            _message = message;
            _delay = delay;
        }

        public void Start()
        {
            if (_spinnerTask != null)
                return;

            _cts = new CancellationTokenSource();
            _spinnerTask = Task.Run(() => Spin(_cts.Token));
        }

        public async Task StopAsync(string? completedMessage = null)
        {
            if (_cts == null) return;

            _cts.Cancel();

            try
            {
                if (_spinnerTask != null)
                    await _spinnerTask;
            }
            catch (TaskCanceledException) { }

            ClearLine();

            if (!string.IsNullOrWhiteSpace(completedMessage))
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine(completedMessage);
                Console.ResetColor();
            }
        }

        private async Task Spin(CancellationToken token)
        {
            int counter = 0;

            while (!token.IsCancellationRequested)
            {
                Console.Write("\r");

                // Message (ขาว)
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write($"{_message} ");

                // Spinner (เปลี่ยนสี)
                Console.ForegroundColor = _colors[counter % _colors.Length];
                Console.Write(_spinner[counter % _spinner.Length]);

                Console.ResetColor();

                counter++;
                await Task.Delay(_delay, token);
            }
        }

        private void ClearLine()
        {
            Console.Write("\r");
            Console.Write(new string(' ', Console.WindowWidth - 1));
            Console.Write("\r");
        }

        public void Dispose()
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }
    }
}