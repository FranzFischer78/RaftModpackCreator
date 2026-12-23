using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ModpacksMod
{
    /// <summary>Starts Raft again with the mod loader once the running game has closed.</summary>
    public static class GameRestart
    {
        // The mod loader starts with the game if this is set, even without its launcher.
        const string LoaderArgument = "-rml";

        // Raft adds this and the number after it when it is started by an invite.
        const string InviteArgument = "+connect_lobby";

        /// <summary>Waits in the background for Raft to close. The caller has to close it.</summary>
        public static void Prepare()
        {
            int id;
            string file;
            using (var raft = Process.GetCurrentProcess())
            {
                id = raft.Id;
                file = raft.MainModule.FileName;
            }

            // Checks twice a second for up to two minutes. Raft is only started again once the old process is gone.
            var script = "$ErrorActionPreference = 'SilentlyContinue'; "
                + "for ($i = 0; $i -lt 240 -and (Get-Process -Id " + id + "); $i++) { Start-Sleep -Milliseconds 500 }; "
                + "if (-not (Get-Process -Id " + id + ")) "
                + "{ Start-Process -FilePath " + Text(file) + " -ArgumentList " + Text(string.Join(" ", Arguments().Select(Quote)))
                + " -WorkingDirectory " + Text(Path.GetDirectoryName(file)) + " }";
            using (Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoProfile -NonInteractive -Command \"" + script.Replace("\"", "\\\"") + "\"",
                UseShellExecute = false,
                CreateNoWindow = true
            }))
            {
            }
        }

        // PowerShell ends a text at any of these quotes unless they are doubled.
        static string Text(string value)
        {
            return "'" + Regex.Replace(value, "['\u2018-\u201B]", "$0$0") + "'";
        }

        static List<string> Arguments()
        {
            var arguments = Environment.GetCommandLineArgs().Skip(1).ToList();
            var invite = arguments.FindIndex(a => Slugs.Same(a, InviteArgument));
            if (invite >= 0)
                arguments.RemoveRange(invite, Math.Min(2, arguments.Count - invite));
            if (!arguments.Any(a => Slugs.Same(a, LoaderArgument)))
                arguments.Add(LoaderArgument);
            return arguments;
        }

        static string Quote(string argument)
        {
            return argument.Length == 0 || argument.Contains(" ") ? "\"" + argument + "\"" : argument;
        }
    }
}
