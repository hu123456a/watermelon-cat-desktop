using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WatermelonCat
{
    internal sealed class PetPreferences
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WatermelonCat", "preferences.ini");
        public int Size = 100;
        public bool Follow = true, Top = true, Sleep = true, Effects = true, Through, Sync, Sound;

        public static PetPreferences Read()
        {
            var result = new PetPreferences();
            try
            {
                if (!File.Exists(FilePath)) return result;
                foreach (string line in File.ReadLines(FilePath))
                {
                    int value;
                    int separator = line.IndexOf('=');
                    if (separator < 0 || !int.TryParse(line.Substring(separator+1), out value)) continue;
                    switch (line.Substring(0,separator))
                    {
                        case "size": result.Size = Math.Max(60,Math.Min(160,value)); break;
                        case "follow": result.Follow = value == 1; break;
                        case "top": result.Top = value == 1; break;
                        case "sleep": result.Sleep = value == 1; break;
                        case "effects": result.Effects = value == 1; break;
                        case "through": result.Through = value == 1; break;
                        case "sync": result.Sync = value == 1; break;
                        case "sound": result.Sound = value == 1; break;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return result;
        }

        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                string pending = FilePath+".tmp";
                File.WriteAllLines(pending, new[] { Setting("size",Size), Setting("follow",Follow),
                    Setting("top",Top), Setting("sleep",Sleep), Setting("effects",Effects), Setting("through",Through),
                    Setting("sync",Sync), Setting("sound",Sound) });
                if (File.Exists(FilePath)) File.Replace(pending,FilePath,null);
                else File.Move(pending,FilePath);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static string Setting(string key, bool value) { return Setting(key,value ? 1 : 0); }
        private static string Setting(string key, int value) { return key+"="+value.ToString(CultureInfo.InvariantCulture); }
    }

    internal sealed class SettingsWindow : Window
    {
        private static readonly Brush Paper = PetSurface.Paint(248,249,242), Card = PetSurface.Paint(255,255,251);
        private static readonly Brush Ink = PetSurface.Paint(34,52,42), Muted = PetSurface.Paint(83,107,89);
        private static readonly Brush Edge = PetSurface.Paint(224,233,218), Leaf = PetSurface.Paint(47,88,66);
        private static readonly Brush ButtonTint = PetSurface.Paint(232,240,225);
        private readonly PetWindow pet;
        private readonly PetPreferences values;
        private readonly TextBlock scaleLabel;
        private readonly TextBlock status;
        private readonly CheckBox keyboard;
        private readonly CheckBox floating;
        private readonly CheckBox displaySync;
        private readonly CheckBox audio;
        private readonly Slider slider;

        public SettingsWindow(PetWindow pet, ImageSource portrait)
        {
            this.pet = pet;
            values = pet.Preferences;
            Title = "西瓜猫 · 桌面设置";
            Width = 460; Height = 636;
            MinWidth = 412; MinHeight = 565;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Paper;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 13;
            Foreground = Ink;

            var page = new StackPanel { Margin = new Thickness(20,18,20,18) };
            var banner = new Grid { Height = 137, ClipToBounds = true };
            banner.Children.Add(new Border { CornerRadius = new CornerRadius(15),
                Background = new LinearGradientBrush(Color.FromRgb(52,89,65), Color.FromRgb(75,119,82), 25) });
            var rings = new Canvas { Width = 174, Height = 137, HorizontalAlignment = HorizontalAlignment.Right,
                                     IsHitTestVisible = false };
            var orbit = new System.Windows.Shapes.Ellipse { Width=160,Height=160, Stroke=PetSurface.Paint(240,247,219,95),
                          StrokeThickness=1, Fill=PetSurface.Paint(218,235,182,74) };
            Canvas.SetLeft(orbit,3); Canvas.SetTop(orbit,-10); rings.Children.Add(orbit);
            var image = new Image { Source = portrait, Width = 115, Height = 132, Stretch = Stretch.Uniform };
            Canvas.SetLeft(image,25); Canvas.SetTop(image,12); rings.Children.Add(image);
            banner.Children.Add(rings);
            var headline = new StackPanel { Margin = new Thickness(22,0,126,0), VerticalAlignment = VerticalAlignment.Center };
            headline.Children.Add(Label("西瓜猫",30,PetSurface.Paint(250,253,241),true));
            status = Label("",12,PetSurface.Paint(236,248,224));
            status.Margin = new Thickness(1,8,0,0); headline.Children.Add(status);
            banner.Children.Add(headline); page.Children.Add(banner);

            var gestures = new StackPanel();
            gestures.Children.Add(Label("表情与动作",15,Ink,true));
            var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 6, Margin = new Thickness(0,10,0,0) };
            AddGesture(buttons,"逗一下","tap");
            AddGesture(buttons,"摸摸头","pet");
            AddGesture(buttons,"眨个眼","blink");
            AddGesture(buttons,"吓一跳","surprise");
            AddGesture(buttons,"打哈欠","yawn");
            AddGesture(buttons,"跳舞","dance");
            gestures.Children.Add(buttons);
            page.Children.Add(Section(gestures));

            var sizing = new StackPanel();
            var sizeHeader = new DockPanel();
            scaleLabel = Label(values.Size+"%",14,Leaf,true);
            DockPanel.SetDock(scaleLabel,Dock.Right); sizeHeader.Children.Add(scaleLabel);
            sizeHeader.Children.Add(Label("宠物大小",15,Ink,true)); sizing.Children.Add(sizeHeader);
            slider = new Slider { Minimum=60,Maximum=160,TickFrequency=5,IsSnapToTickEnabled=true,Value=values.Size,
                                  Margin=new Thickness(0,10,0,2), Foreground=Leaf, SmallChange=5, LargeChange=15 };
            System.Windows.Automation.AutomationProperties.SetName(slider,"宠物大小");
            slider.ValueChanged += delegate {
                values.Size=(int)slider.Value; scaleLabel.Text=values.Size+"%"; pet.ApplyPreferences();
            };
            sizing.Children.Add(slider);
            page.Children.Add(Section(sizing));

            var behavior = new StackPanel();
            behavior.Children.Add(Label("桌面行为",15,Ink,true));
            var controls = new System.Windows.Controls.Primitives.UniformGrid { Columns=2, Margin=new Thickness(0,8,0,3) };
            keyboard = Toggle(controls, "全局键盘联动", pet.KeyboardEnabled, chosen => { pet.SetKeyboard(chosen); Refresh(); });
            floating = Toggle(controls, "键盘飘字", pet.FloatingEnabled, chosen => { pet.SetFloatingKeys(chosen); Refresh(); });
            Toggle(controls, "鼠标追踪", values.Follow, chosen => { values.Follow=chosen; pet.ApplyPreferences(); });
            Toggle(controls, "始终置顶", values.Top, chosen => { values.Top=chosen; pet.ApplyPreferences(); });
            Toggle(controls, "闲置打盹", values.Sleep, chosen => { values.Sleep=chosen; pet.ApplyPreferences(); });
            Toggle(controls, "附加表情特效", values.Effects, chosen => { values.Effects=chosen; pet.ApplyPreferences(); });
            Toggle(controls, "鼠标穿透", values.Through, chosen => { values.Through=chosen; pet.ApplyPreferences(); });
            displaySync = Toggle(controls, "跟随屏幕刷新率", values.Sync, chosen => { values.Sync=chosen; pet.ApplyPreferences(); });
            audio = Toggle(controls, "动作音效", values.Sound, chosen => { values.Sound=chosen; pet.ApplyPreferences(); });
            behavior.Children.Add(controls);
            var actions = new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,7,0,0) };
            actions.Children.Add(ActionButton("重置位置", pet.ResetPosition));
            actions.Children.Add(ActionButton("按键预览", pet.ShowPreview));
            behavior.Children.Add(actions);
            page.Children.Add(Section(behavior));
            var note = Label("键盘飘字适用于可识别的普通输入框。开启鼠标穿透后，可从任务栏通知区重新打开设置。",11,Muted);
            note.TextWrapping=TextWrapping.Wrap; note.Margin=new Thickness(2,10,2,0);
            page.Children.Add(note);
            Content = new ScrollViewer { Content=page, Background=Paper, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                                         HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
            Refresh();
        }

        private void AddGesture(Panel buttons, string label, string action)
        {
            var button=ActionButton(label, delegate { pet.Express(action); });
            buttons.Children.Add(button);
        }

        public void Refresh()
        {
            keyboard.IsChecked=pet.KeyboardEnabled;
            floating.IsChecked=pet.FloatingEnabled;
            displaySync.IsChecked=values.Sync;
            audio.IsChecked=values.Sound;
            status.Text=pet.FloatingEnabled ? "键盘飘字已开启" : pet.KeyboardEnabled ? "键盘联动已开启 · 节奏" : "键盘联动已关闭";
        }

        private static TextBlock Label(string text, double size, Brush color, bool bold = false)
        {
            return new TextBlock { Text=text,FontSize=size,Foreground=color,FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal };
        }

        private static Border Section(UIElement content)
        {
            return new Border { Child=content,Margin=new Thickness(0,12,0,0),Padding=new Thickness(13,11,13,11),
                                Background=Card,BorderBrush=Edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11) };
        }

        private static CheckBox Toggle(Panel parent, string name, bool value, Action<bool> action)
        {
            var check = new CheckBox { Content=name,IsChecked=value,Margin=new Thickness(0,4,0,4),Foreground=Ink };
            check.Click += delegate { action(check.IsChecked == true); };
            parent.Children.Add(check);
            return check;
        }

        private static Button ActionButton(string caption, Action action)
        {
            var button = new Button { Content=caption,Height=32,Padding=new Thickness(8,0,8,0),
                Margin=new Thickness(0,0,4,0),Background=ButtonTint,Foreground=Ink,BorderBrush=Edge,FontSize=12 };
            button.Click += delegate { action(); };
            return button;
        }
    }
}
