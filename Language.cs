using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LocalPresence
{
    // Keep language separate: switching UI must never change permission to share.
    internal sealed partial class Settings
    {
        string LanguageFile { get { return Path.Combine(Folder, "language.txt"); } }
        internal bool English
        {
            get
            {
                try
                {
                    var file = new FileInfo(LanguageFile);
                    if (file.Exists && file.Length <= 8 &&
                        (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        (file.Directory.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        var language = File.ReadAllText(LanguageFile).Trim();
                        if (language == "en" || language == "ru") return language == "en";
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru";
            }
        }

        internal bool SaveLanguage(bool english)
        {
            try
            {
                var dir = Directory.CreateDirectory(Folder);
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    (File.Exists(LanguageFile) && (File.GetAttributes(LanguageFile) & FileAttributes.ReparsePoint) != 0)) return false;
                File.WriteAllText(LanguageFile, english ? "en" : "ru", Encoding.ASCII);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
