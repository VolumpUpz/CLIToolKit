using System;
using System.Collections.Generic;
using System.Text;

namespace SearchFileInFolder
{
    public static class Logger
    {
        private static readonly object _lock = new();

        public static void Info(string message, params object[] args)
            => Write("INFO", message, ConsoleColor.Blue, args);

        public static void Success(string message, params object[] args)
            => Write("SUCCESS", message, ConsoleColor.Green, args);

        public static void Warning(string message, params object[] args)
            => Write("WARNING", message, ConsoleColor.Yellow, args);

        public static void Error(string message, params object[] args)
            => Write("ERROR", message, ConsoleColor.Red, args);

        private static void Write(string level, string message, ConsoleColor levelColor, params object[] args)
        {
            lock (_lock)
            {
                string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                string formattedMessage = args?.Length > 0
                    ? string.Format(message, args)
                    : message;
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write($"[{timestamp}] ");

                Console.ForegroundColor = levelColor;
                Console.Write($"[{level}] ");

                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine(formattedMessage);

                Console.ResetColor();
            }
        }
    }
}
