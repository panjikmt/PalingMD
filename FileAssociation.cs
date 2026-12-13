using System;
using System.IO;
using Microsoft.Win32;

namespace PalingMD;

/// <summary>Registers PalingMD as the default handler for .md files (HKCU, no admin required).</summary>
internal static class FileAssociation
{
    private const string ProgId = "PalingMD.md";
    private const string Ext = ".md";

    public static void EnsureRegistered()
    {
        try
        {
            string exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return;
            string command = $"\"{exe}\" \"%1\"";

            using var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Ext);
            extKey.SetValue("", ProgId);

            using var progKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId);
            progKey.SetValue("", "PalingMD Markdown Document");

            using var iconKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId + @"\DefaultIcon");
            iconKey.SetValue("", exe + ",0");

            using var cmdKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId + @"\shell\open\command");
            cmdKey.SetValue("", command);
        }
        catch
        {
            // best effort; file association is a convenience, not a hard requirement
        }
    }
}
