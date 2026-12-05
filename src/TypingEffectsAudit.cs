using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace WatermelonCat
{
    internal sealed class TypingEffectsAudit
    {
        private readonly string directory;
        private string last;
        public int Pulses;
        public int Approved;

        public TypingEffectsAudit(string directory)
        {
            this.directory=directory;
            Directory.CreateDirectory(directory);
        }

        public void Observe(bool allowed,int visible,bool standing,double board)
        {
            string line=String.Format(CultureInfo.InvariantCulture,"{0}\t{1}\t{2}\t{3}\t{4}\t{5}",
                allowed?1:0,visible,Pulses,Approved,standing?1:0,(int)(board*10));
            if (line==last) return;
            last=line;
            File.WriteAllText(Path.Combine(directory,"state.tsv"),line);
        }

        public static int RunEditorFixture(string directory)
        {
            var app=new Application();
            var panel=new StackPanel { Margin=new Thickness(25),Background=System.Windows.Media.Brushes.White };
            var edit=new TextBox { Height=31 };
            var password=new PasswordBox { Height=31 };
            var readOnly=new TextBox { Height=31,IsReadOnly=true,Text="只读区域" };
            foreach (var control in new Control[] { edit,password,readOnly }) InputMethod.SetIsInputMethodEnabled(control,false);
            panel.Children.Add(new TextBlock { Text="普通输入框", Margin=new Thickness(0,0,0,6) });
            panel.Children.Add(edit);
            panel.Children.Add(new TextBlock { Text="密码框", Margin=new Thickness(0,14,0,6) });
            panel.Children.Add(password);
            panel.Children.Add(new TextBlock { Text="只读框", Margin=new Thickness(0,14,0,6) });
            panel.Children.Add(readOnly);
            var window=new Window { Title="西瓜猫 · 独立输入控件验收",Width=420,SizeToContent=SizeToContent.Height,
                                     WindowStartupLocation=WindowStartupLocation.Manual,Left=72,Top=65,
                                     Content=panel,Topmost=true };
            window.Loaded+=delegate {
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {
                    window.Activate();
                    window.UpdateLayout();
                    long handle=new WindowInteropHelper(window).Handle.ToInt64();
                    Point normal=edit.PointToScreen(new Point(edit.ActualWidth*.4,15));
                    Point secret=password.PointToScreen(new Point(password.ActualWidth*.4,15));
                    Point locked=readOnly.PointToScreen(new Point(readOnly.ActualWidth*.4,15));
                    File.WriteAllText(Path.Combine(directory,"editor.tsv"),String.Format(CultureInfo.InvariantCulture,
                        "{0}\t{1:0}\t{2:0}\t{3:0}\t{4:0}\t{5:0}\t{6:0}",handle,normal.X,normal.Y,secret.X,secret.Y,locked.X,locked.Y));
                }));
            };
            return app.Run(window);
        }
    }
}
