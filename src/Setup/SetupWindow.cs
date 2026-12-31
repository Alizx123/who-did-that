using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;

namespace WhoDidThat.Setup
{
    /// <summary>A dark room that gets brighter with every step. Removing the program turns the lamp off again.</summary>
    class SetupWindow : Window
    {
        static Brush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        static readonly Brush Night = B("#0A1C21"), Wall = B("#1F434B"), Mist = B("#9DB5B5"), Light = B("#FFF0D2");
        static readonly Uri Base = new Uri("pack://application:,,,/");
        static readonly FontFamily Hand = new FontFamily(Base, "./Fonts/#Aref Ruqaa, Segoe UI"), Plain = new FontFamily(Base, "./Fonts/#IBM Plex Sans Arabic, Segoe UI");

        public enum Step { Start, Choose, Working, Done, Failed, AskRemove, Removed }
        readonly bool remove; readonly Options options; readonly string before = Work.InstalledVersion;
        bool arabic = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar", history; Step step; string error;
        LampRoom room; FrameworkElement bar; TextBlock percent; CancellationTokenSource stop; bool working;

        public SetupWindow(bool remove)
        {
            this.remove = remove; options = Options.Current();
            Width = 780; Height = 520; ResizeMode = ResizeMode.CanMinimize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Night; UseLayoutRounding = true;
            Icon = BitmapFrame.Create(new Uri(Base, "app.ico"));
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 36, ResizeBorderThickness = new Thickness(0), GlassFrameThickness = new Thickness(0, 0, 0, 1), UseAeroCaptionButtons = false });
            Closing += (s, e) => { if (working) { e.Cancel = true; if (stop != null) stop.Cancel(); } };
            Closed += (s, e) => { if (step == Step.Removed) Work.RemoveSelf(); };
            Go(remove ? Step.AskRemove : Step.Start);
        }

        string T(string ar, string en) { return arabic ? ar : en; }
        static double Brightness(Step s) { switch (s) { case Step.Start: return .12; case Step.Choose: case Step.Working: return .3; case Step.Done: return 1; case Step.AskRemove: return .55; default: return 0; } }

        public void Go(Step to)
        {
            step = to; Title = remove ? T("إزالة مين عمل كده؟", "Remove Who Did That") : T("تسطيب مين عمل كده؟", "Who Did That setup");
            room = new LampRoom(Brightness(to), to == Step.Done || to == Step.Removed || to == Step.AskRemove ? null : LampRoom.Unknown(), true);
            var words = new DockPanel { Margin = new Thickness(36, 14, 20, 26) }; Grid.SetRow(words, 1);
            var feet = new WrapPanel(); DockPanel.SetDock(feet, Dock.Bottom); words.Children.Add(feet); var p = new StackPanel(); words.Children.Add(p);
            void Add(params UIElement[] all) { foreach (var e in all) p.Children.Add(e); }
            void Foot(string text, Action click, bool main = false) { feet.Children.Add(Button(text, click, main)); }
            switch (to)
            {
                case Step.Start:
                    Add(Head(T("مين عمل كده؟", "Who Did That?"), 46), Text(T("برنامج يقولك مين خطف الشاشة، ومين فتح الشباك الأسود، ومين صحّى الجهاز.", "It tells you who took the screen, who opened that black window, and who woke the PC."), 17),
                        Text(T("مجاني ومفتوح المصدر. كل حاجة بتفضل على جهازك.", "Free and open source. Everything stays on this PC."), 15, Mist, 14));
                    if (before != null) Add(Text(T("عندك نسخة " + before + "، وهتتحدّث لـ " + Work.Version + ". سجلك وإعداداتك هيفضلوا.", "You have version " + before + ". It will be updated to " + Work.Version + ", and your history and settings stay."), 15, null, 14));
                    Foot(T("ابدأ", "Start"), () => Go(Step.Choose), true); Foot(arabic ? "English" : "العربية", () => { arabic = !arabic; Go(Step.Start); }); Foot(T("إلغاء", "Cancel"), Close); break;
                case Step.Choose:
                    Add(Head(T("نراقب إيه؟", "What to watch?"), 40),
                        Check(T("مين خطف الشاشة والشباك الأسود", "Who took the screen, and black windows"), T("أساس البرنامج، وشغال من غير أي صلاحية", "The heart of the program. Needs no special rights"), true, null),
                        Check(T("تفاصيل أكتر بصلاحية Admin", "More details with admin rights"), T("مين مانع الجهاز ينام، والبرامج اللي بتقفل في لمح البصر", "Who keeps the PC awake, and programs gone in a blink"), options.Admin, v => options.Admin = v),
                        Check(T("يبدأ مع الويندوز", "Start with Windows"), T("عشان يشوف الحادثة وقت ما تحصل", "So it sees things when they happen"), options.Autostart, v => options.Autostart = v),
                        Check(T("أيقونة على سطح المكتب", "Icon on the desktop"), null, options.Desktop, v => options.Desktop = v),
                        Text(T("مش بنسجل اللي بتكتبه ولا عناوين الشبابيك.", "What you type and window titles are never recorded."), 14, Mist, 8));
                    Foot(before == null ? T("سطّب", "Install") : T("حدّث", "Update"), Install, true); Foot(T("رجوع", "Back"), () => Go(Step.Start)); break;
                case Step.Working:
                    Add(Head(remove ? T("بنطفّي اللمبة", "Turning off the lamp") : T("بننوّر المكان", "Lighting the room"), 40), Text(remove ? T("بنشيل ملفات البرنامج.", "Removing the program's files.") : T("بننقل ملفات البرنامج.", "Copying the program's files."), 16));
                    var fill = new Border { Background = Light, CornerRadius = new CornerRadius(4), RenderTransformOrigin = new Point(0, 0), RenderTransform = new ScaleTransform(0, 1) }; bar = fill;
                    Add(new Border { Height = 8, Background = Wall, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 24, 0, 8), Child = fill, ClipToBounds = true }, percent = Text("0%", 15, Mist));
                    if (!remove) Foot(T("إلغاء", "Cancel"), () => { if (stop != null) stop.Cancel(); }); break;
                case Step.Done:
                    Add(Head(T("اللمبة نوّرت", "The lamp is on"), 46), Text(options.Autostart ? T("البرنامج شغال جنب الساعة، وهيبدأ مع الويندوز كل مرة.", "It is running next to the clock and will start with Windows.") : T("البرنامج شغال جنب الساعة دلوقتي.", "It is running next to the clock now."), 17),
                        Text(T("لو حصلت حاجة غريبة، دوس على اللمبة أو Ctrl+Alt+W وهتعرف مين.", "When something odd happens, click the lamp or press Ctrl\u2060+\u2060Alt\u2060+\u2060W to see who did it."), 15, Mist, 14));
                    Foot(T("افتح البرنامج", "Open it"), () => { Work.OpenApp(); Close(); }, true); Foot(T("إنهاء", "Finish"), Close); break;
                case Step.Failed:
                    Add(Head(T("ما كملناش", "It did not finish"), 40), Text(remove ? T("فيه ملف ما اتشالش. جرّب تاني بعد ريستارت.", "A file could not be removed. Try again after a restart.") : T("كل حاجة رجعت زي ما كانت. جرّب تاني.", "Everything is back as it was. Please try again."), 16), Text(error, 14, Mist, 14));
                    Foot(T("جرّب تاني", "Try again"), () => Go(remove ? Step.AskRemove : Step.Choose), true); Foot(T("إنهاء", "Finish"), Close); break;
                case Step.AskRemove:
                    Add(Head(T("نطفّي اللمبة؟", "Turn off the lamp?"), 44), Text(T("هنشيل البرنامج والمراقب من جهازك.", "This removes the program and its recorder from your PC."), 16));
                    int left = Work.ChangesLeft();
                    if (left > 0) Add(Text(T("فيه " + left + " من تغييراتك لسه شغالة (مهمة واقفة أو جهاز ممنوع يصحّي الكمبيوتر)، وهتفضل كده بعد ما البرنامج يتشال. لو عايز ترجّعها، افتح البرنامج الأول على صفحة «اللي غيّرته».", left + " of your changes still apply (a stopped task or a device kept from waking the PC) and will stay after this. To put them back, open the program first and go to \"Your changes\"."), 15, null, 12));
                    var c = Check(T("امسح السجل والإعدادات كمان", "Also remove the history and settings"), T("من غيرها بيفضلوا لو سطّبت البرنامج تاني", "Otherwise they stay in case you install it again"), history, v => history = v); c.Margin = new Thickness(0, 18, 0, 0); Add(c);
                    Foot(T("شيل البرنامج", "Remove it"), Remove, true); if (left > 0) Foot(T("افتح البرنامج", "Open the program"), () => { Work.OpenApp(); Close(); }); Foot(T("إلغاء", "Cancel"), Close); break;
                case Step.Removed:
                    Add(Head(T("اللمبة اتطفت", "The lamp is off"), 46), Text(T("البرنامج اتشال من جهازك.", "The program is gone from your PC."), 17)); Foot(T("إنهاء", "Finish"), Close, true); break;
            }
            var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) }); g.RowDefinitions.Add(new RowDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
            Grid.SetColumn(room, 1); Grid.SetRowSpan(room, 2); g.Children.Add(room);
            var caption = Text(Title, 13, Mist); caption.VerticalAlignment = VerticalAlignment.Center; caption.Margin = new Thickness(14, 0, 0, 0); g.Children.Add(caption);
            var x = Glyph("M0.5,0.5 L10.5,10.5 M10.5,0.5 L0.5,10.5", T("قفل", "Close"), Close); var min = Glyph("M0.5,5.5 H10.5", T("تصغير", "Minimize"), () => WindowState = WindowState.Minimized);
            var caps = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; caps.Children.Add(min); caps.Children.Add(x); Grid.SetColumn(caps, 1); g.Children.Add(caps);
            g.Children.Add(words); g.FlowDirection = arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; Content = new Border { Child = g, Background = Night };
        }

        public static void Shots(string folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            foreach (var ar in new[] { true, false })
            {
                var w = new SetupWindow(false) { arabic = ar, error = "Example error.", Left = -4000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false }; w.Show();
                foreach (Step s in Enum.GetValues(typeof(Step)))
                {
                    w.Go(s); if (s == Step.Working) w.Progress(.6); w.room.SetLight(s == Step.Working ? .72 : Brightness(s), false);
                    w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    var v = (FrameworkElement)w.Content; var b = new RenderTargetBitmap((int)v.ActualWidth, (int)v.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(v);
                    var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (var f = System.IO.File.Create(System.IO.Path.Combine(folder, (ar ? "ar-" : "en-") + (int)s + "-" + s + ".png"))) e.Save(f);
                }
                w.step = Step.Start; w.Close();
            }
        }

        void Progress(double p) { Dispatcher.BeginInvoke((Action)(() => { ((ScaleTransform)((FrameworkElement)bar).RenderTransform).ScaleX = p; percent.Text = (int)(p * 100) + "%"; room.SetLight(remove ? .55 * (1 - p) : .3 + .7 * p, false); })); }

        async void Install()
        {
            Go(Step.Working); working = true; stop = new CancellationTokenSource(); var next = Step.Done; double shown = -1;
            try { await RunSta(() => Work.Install(options, p => { if (p - shown >= .01 || p >= 1) { shown = p; Progress(p); } }, stop.Token)); }
            catch (OperationCanceledException) { next = Step.Choose; } catch (Exception ex) { Work.Log(ex); error = ex.Message; next = Step.Failed; }
            working = false; stop = null; Go(next);
        }
        async void Remove()
        {
            Go(Step.Working); working = true; var next = Step.Removed;
            try { await RunSta(() => Work.Uninstall(history, Progress)); } catch (Exception ex) { Work.Log(ex); error = ex.Message; next = Step.Failed; }
            working = false; Go(next);
        }
        /// <summary>The shortcut part of Windows wants this kind of thread.</summary>
        static Task RunSta(Action a) { var t = new TaskCompletionSource<bool>(); var th = new Thread(() => { try { a(); t.SetResult(true); } catch (Exception ex) { t.SetException(ex); } }) { IsBackground = false }; th.SetApartmentState(ApartmentState.STA); th.Start(); return t.Task; }

        static TextBlock Text(string s, double size, Brush color = null, double top = 0, bool bold = false) { return new TextBlock { Text = s, FontSize = size, FontFamily = Plain, Foreground = color ?? Light, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal }; }
        static TextBlock Head(string s, double size) { var t = Text(s, size); t.FontFamily = Hand; t.FontWeight = FontWeights.Bold; t.Margin = new Thickness(0, 0, 0, 8); return t; }

        static ControlTemplate Flat(double corner)
        {
            var c = new FrameworkElementFactory(typeof(ContentPresenter)); c.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center); c.SetValue(HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            var b = new FrameworkElementFactory(typeof(Border)); b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty)); b.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty)); b.SetValue(Border.CornerRadiusProperty, new CornerRadius(corner)); b.AppendChild(c);
            var t = new ControlTemplate(typeof(ButtonBase)) { VisualTree = b }; var over = new Trigger { Property = IsMouseOverProperty, Value = true }; over.Setters.Add(new Setter(OpacityProperty, .82)); t.Triggers.Add(over); return t;
        }
        static Button Button(string text, Action click, bool main)
        {
            var b = new Button { Template = Flat(6), Background = main ? Light : Wall, Padding = new Thickness(20, 8, 20, 9), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, IsDefault = main, Content = new TextBlock { Text = text, FontFamily = Plain, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = main ? Night : Light } };
            AutomationProperties.SetName(b, text); b.Click += (s, e) => click(); return b;
        }
        static Button Glyph(string data, string name, Action click)
        {
            var b = new Button { Template = Flat(0), Width = 46, Height = 36, Background = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Center, IsTabStop = false, Content = new Path { Data = Geometry.Parse(data), Stroke = Mist, StrokeThickness = 1, Width = 11, Height = 11 } };
            AutomationProperties.SetName(b, name); WindowChrome.SetIsHitTestVisibleInChrome(b, true); b.Click += (s, e) => click(); return b;
        }
        static FrameworkElement Check(string text, string more, bool on, Action<bool> set)
        {
            var mark = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(2), FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 12, 0) };
            var w = new StackPanel(); w.Children.Add(Text(text, 15, null, 0, true)); if (more != null) w.Children.Add(Text(more, 14, Mist));
            var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(mark); row.Children.Add(w);
            var b = new ToggleButton { Template = Flat(4), Background = Brushes.Transparent, IsChecked = on, IsEnabled = set != null, Content = row, HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 9) };
            AutomationProperties.SetName(b, text); if (more != null) AutomationProperties.SetHelpText(b, more);
            void Paint() { bool v = b.IsChecked == true; var c = set == null ? Mist : Light; mark.Background = v ? c : Brushes.Transparent; mark.BorderBrush = v ? c : Mist; mark.Child = v ? new Path { Data = Geometry.Parse("M3,8 L7,12 L14,3"), Stroke = Night, StrokeThickness = 2.4 } : null; }
            b.Click += (s, e) => { if (set != null) set(b.IsChecked == true); Paint(); }; Paint(); return b;
        }
    }
}
