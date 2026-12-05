using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace WatermelonCat
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length>=2 && args[0]=="--typing-editor-fixture")
                return TypingEffectsAudit.RunEditorFixture(args[1]);
            string smoke = null;
            string capture = null;
            string settingsShot = null;
            string desktopAudit = null;
            string previewTest = null;
            string floatingAudit = null;
            bool selfTest = args.Length >= 2 && args[0] == "--self-test";
            bool openPreview = args.Length == 1 && args[0] == "--open-preview";
            bool floatingStartup = args.Length == 1 && args[0] == "--typing-effects";
            bool highRefresh = false;
            if (args.Length >= 2 && args[0] == "--smoke")
            {
                smoke = args[1];
                highRefresh = args.Length > 2 && args[2] == "--display-sync";
            }
            if (args.Length >= 2 && args[0] == "--capture") capture = args[1];
            if (args.Length >= 2 && args[0] == "--settings-test") settingsShot = args[1];
            if (args.Length >= 2 && args[0] == "--desktop-audit") desktopAudit = args[1];
            if (args.Length >= 2 && args[0] == "--preview-test") previewTest = args[1];
            if (args.Length >= 2 && args[0] == "--typing-effects-audit") floatingAudit = args[1];
            try
            {
                bool first;
                using (var instance = new Mutex(true, "Local\\WatermelonCat.DesktopPet", out first))
                {
                    if (!first && !selfTest && smoke == null && capture == null && settingsShot == null &&
                        desktopAudit == null && previewTest == null && floatingAudit==null) return 0;
                    var assembly=typeof(Program).Assembly;
                    var art = new Artwork(assembly.GetManifestResourceStream("WatermelonCat.Art"),
                                          assembly.GetManifestResourceStream("WatermelonCat.Dance"));
                    if (selfTest) { Verification.Run(art, args[1]); return 0; }
                    var app = new Application();
                    return app.Run(new PetWindow(art,smoke,capture,highRefresh,settingsShot,desktopAudit,previewTest,openPreview,
                                                 floatingStartup,floatingAudit));
                }
            }
            catch (Exception error)
            {
                if (smoke != null || capture != null || selfTest || settingsShot != null || desktopAudit != null || previewTest != null || floatingAudit!=null)
                {
                    string output = floatingAudit != null ? Path.Combine(floatingAudit,"error.txt") :
                                    previewTest != null ? Path.Combine(previewTest,"error.txt") :
                                    desktopAudit != null ? Path.Combine(desktopAudit,"error.txt") :
                                    capture != null ? Path.Combine(capture, "error.txt") :
                                    settingsShot != null ? Path.ChangeExtension(settingsShot, ".txt") : args[1];
                    File.WriteAllText(output, error.ToString());
                }
                else
                    MessageBox.Show("西瓜猫未能启动。\n\n"+error.Message, "西瓜猫", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
