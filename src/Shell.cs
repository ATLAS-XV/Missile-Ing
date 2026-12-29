// The window: what is on it, and what happens when something is chosen.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MissileIng
{
    static class Native
    {
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }

    sealed class FileRow
    {
        public string Name { get; set; }
        public string Size { get; set; }
        public string Status { get; set; }
        public string Path { get; set; }
    }

    sealed class Shell
    {
        public Window W { get; private set; }

        readonly Settings settings;
        readonly bool demo;
        readonly ObservableCollection<FileRow> rows = new ObservableCollection<FileRow>();
        readonly ObservableCollection<FileRow> phone = new ObservableCollection<FileRow>();
        readonly List<string> picked = new List<string>();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        readonly Net net = new Net();
        Mode mode = Mode.Send;
        List<string> addresses = new List<string>();
        int addressAt;

        public Shell(Settings settings, bool demo)
        {
            this.settings = settings;
            this.demo = demo;
            timer.Interval = TimeSpan.FromMilliseconds(200);
            timer.Tick += delegate { Tick(); };
            Build();
            timer.Start();
        }

        T Get<T>(string name) where T : class { return (T)W.FindName(name); }
        static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

        void Build()
        {
            using (StreamReader r = new StreamReader(Resource("Window.xaml")))
                W = (Window)XamlReader.Parse(r.ReadToEnd().Replace("assembly=Missile-Ing", "assembly=" + Assembly.GetExecutingAssembly().GetName().Name));
            using (Stream s = Resource("app.ico"))
            {
                BitmapDecoder icon = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                W.Icon = icon.Frames.OrderBy(f => Math.Abs(f.PixelWidth - 32)).First();
                Get<Image>("Logo").Source = icon.Frames.OrderByDescending(f => f.PixelWidth).First();
            }
            W.SourceInitialized += delegate { int on = 1; Native.DwmSetWindowAttribute(new WindowInteropHelper(W).Handle, 20, ref on, 4); };

            Get<TextBlock>("Caption").Text = L.T("by ATLAS-XV, alpha|από ATLAS-XV, alpha");
            Get<ItemsControl>("Files").ItemsSource = rows;
            Get<ItemsControl>("Phone").ItemsSource = phone;
            Get<QrView>("Qr").Empty = L.T("The QR appears here when you start.|Το QR εμφανίζεται εδώ όταν ξεκινήσεις.");
            Get<Button>("Lang").Content = L.Greek ? "English" : "Ελληνικά";

            Click("Min", delegate { W.WindowState = WindowState.Minimized; });
            Click("Max", delegate { W.WindowState = W.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; });
            Click("Quit", delegate { W.Close(); });
            Click("Go", delegate { if (net.Live) Stop(); else Start(); });
            Click("Send", delegate { SetMode(Mode.Send); });
            Click("Receive", delegate { SetMode(Mode.Receive); });
            Click("Pick", ChooseFiles);
            Click("Change", ChangeFolder);
            Click("Open", OpenFolder);
            Click("Lang", ChangeLanguage);
            Click("Copy", CopyUrl);
            Click("NextIp", NextAddress);

            W.DragOver += delegate(object s, DragEventArgs e)
            {
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && mode == Mode.Send && !net.Live ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            W.Drop += delegate(object s, DragEventArgs e)
            {
                if (mode != Mode.Send || net.Live) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null) AddFiles(files);
            };
            W.StateChanged += delegate
            {
                Get<Button>("Max").Content = W.WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
                ((FrameworkElement)W.Content).Margin = W.WindowState == WindowState.Maximized ? new Thickness(30, 8, 30, 26) : new Thickness(22, 0, 22, 18);
            };
            W.Closing += delegate { timer.Stop(); net.Stop(); };

            addresses = Net.Addresses();
            if (!string.IsNullOrEmpty(settings.Address) && addresses.Contains(settings.Address)) addressAt = addresses.IndexOf(settings.Address);
            if (demo) FillDemo();
            Refresh();
            if (demo) ShowDemo();
        }

        void Click(string name, Action act) { Get<Button>(name).Click += delegate { act(); }; }

        void ChangeLanguage()
        {
            settings.Lang = L.Greek ? "en" : "el";
            settings.Save();
            Process.Start(Assembly.GetExecutingAssembly().Location, demo ? "--demo" : "");
            W.Close();
        }

        void SetMode(Mode next)
        {
            if (net.Live) return;
            mode = next;
            Refresh();
        }

        void ChooseFiles()
        {
            if (mode != Mode.Send || net.Live) return;
            Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.Multiselect = true;
            dialog.Title = L.T("Choose files to send|Διάλεξε αρχεία για αποστολή");
            dialog.Filter = L.T("All files|Όλα τα αρχεία") + "|*.*";
            if (dialog.ShowDialog(W) == true) AddFiles(dialog.FileNames);
        }

        void AddFiles(IEnumerable<string> files)
        {
            foreach (string path in files)
            {
                if (Directory.Exists(path))
                {
                    try { AddFiles(Directory.GetFiles(path)); } catch (Exception) { }
                    continue;
                }
                if (File.Exists(path) && !picked.Contains(path)) picked.Add(path);
            }
            Refresh();
        }

        void Start()
        {
            if (demo)
            {
                Get<TextBlock>("Message").Text = L.T("Demo: nothing is sent.|Επίδειξη: δεν στέλνεται τίποτα.");
                return;
            }
            addresses = Net.Addresses();
            if (addresses.Count == 0)
            {
                Get<TextBlock>("Message").Text = L.T("No local network address. Connect this PC to Wi-Fi or a cable.|Δεν υπάρχει διεύθυνση τοπικού δικτύου. Σύνδεσε το PC σε Wi-Fi ή καλώδιο.");
                return;
            }
            if (addressAt >= addresses.Count) addressAt = 0;
            if (mode == Mode.Send && picked.Count == 0)
            {
                Get<TextBlock>("Message").Text = L.T("Choose a file first.|Διάλεξε πρώτα ένα αρχείο.");
                return;
            }
            try
            {
                Directory.CreateDirectory(settings.Folder);
                net.Start(mode, addresses[addressAt], picked, settings.Folder);
                settings.Address = addresses[addressAt];
                settings.Save();
                Get<QrView>("Qr").Show(Qr.Encode(net.Url));
            }
            catch (Exception e)
            {
                Get<TextBlock>("Message").Text = e.Message;
            }
            Refresh();
        }

        void Stop()
        {
            net.Stop();
            Get<QrView>("Qr").Show(null);
            Refresh();
        }

        void NextAddress()
        {
            addresses = Net.Addresses();
            if (addresses.Count == 0) return;
            addressAt = (addressAt + 1) % addresses.Count;
            settings.Address = addresses[addressAt];
            settings.Save();
            if (net.Live)
            {
                Mode keep = mode;
                List<string> files = new List<string>(picked);
                net.Stop();
                try
                {
                    net.Start(keep, addresses[addressAt], files, settings.Folder);
                    Get<QrView>("Qr").Show(Qr.Encode(net.Url));
                }
                catch (Exception e) { Get<TextBlock>("Message").Text = e.Message; }
            }
            Refresh();
        }

        void CopyUrl()
        {
            string url = net.Live ? net.Url : "";
            if (url.Length == 0) return;
            try { Clipboard.SetText(url); } catch (Exception) { }
        }

        void Tick()
        {
            if (!net.Live) return;
            RefreshLists();
            double level = net.Total > 0 ? (double)net.Moved / net.Total : 0;
            Get<Meter>("Meter").Level = level;
            Get<TextBlock>("Moved").Text = net.Moved > 0 ? Net.SizeText(net.Moved) + (net.Total > 0 ? " / " + Net.SizeText(net.Total) : "") : "";
            if (!string.IsNullOrEmpty(net.Current))
                Get<TextBlock>("Message").Text = L.F("Moving {0}|Μεταφέρεται {0}", net.Current);
        }

        void Refresh()
        {
            Get<Button>("Send").Tag = mode == Mode.Send ? "on" : "";
            Get<Button>("Receive").Tag = mode == Mode.Receive ? "on" : "";
            Get<Button>("Send").IsEnabled = !net.Live;
            Get<Button>("Receive").IsEnabled = !net.Live;
            Get<Button>("Pick").Visibility = mode == Mode.Send && !net.Live ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("Pick").Content = L.T("Choose|Διάλεξε");
            Get<TextBlock>("ListTitle").Text = mode == Mode.Send ? L.T("Files to send|Αρχεία για αποστολή") : L.T("Files that arrived|Αρχεία που έφτασαν");
            Get<TextBlock>("Folder").Text = settings.Folder;
            Get<TextBlock>("Folder").Visibility = mode == Mode.Receive ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("Change").Visibility = mode == Mode.Receive ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("Open").Visibility = mode == Mode.Receive ? Visibility.Visible : Visibility.Collapsed;

            if (net.Live)
            {
                Get<TextBlock>("Headline").Text = mode == Mode.Send ? L.T("SENDING|ΣΤΕΛΝΕΙ") : L.T("WAITING|ΠΕΡΙΜΕΝΕΙ");
                Get<TextBlock>("Message").Text = mode == Mode.Send
                    ? L.T("The phone opens this page. Tap Download.|Το κινητό ανοίγει αυτή τη σελίδα. Πάτα Κατέβασε.")
                    : L.T("The phone opens a page to send files here.|Το κινητό ανοίγει σελίδα για να στείλει αρχεία εδώ.");
                Get<TextBlock>("GoHead").Text = L.T("STOP|ΣΤΟΠ");
                Get<TextBlock>("GoSub").Text = L.T("and close the local link|και κλείσιμο της τοπικής σύνδεσης");
                Get<TextBlock>("Url").Text = net.Url;
                Get<TextBlock>("Url").Visibility = Visibility.Visible;
                Get<TextBlock>("Where").Text = L.F("Open this on the other device, same Wi-Fi.|Άνοιξε αυτό στην άλλη συσκευή, στο ίδιο Wi-Fi.");
                Get<Button>("Copy").Visibility = Visibility.Visible;
                Get<Button>("NextIp").Visibility = addresses.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                Get<TextBlock>("Headline").Text = mode == Mode.Send ? L.T("SEND|ΑΠΟΣΤΟΛΗ") : L.T("RECEIVE|ΛΗΨΗ");
                Get<TextBlock>("Message").Text = mode == Mode.Send
                    ? L.T("Put a file, a video, anything. Then start, and scan.|Βάλε αρχείο, βίντεο, οτιδήποτε. Μετά ξεκίνα και σκάναρε.")
                    : L.T("Start, scan with the phone, and send files here.|Ξεκίνα, σκάναρε με το κινητό και στείλε αρχεία εδώ.");
                Get<TextBlock>("GoHead").Text = L.T("START|ΕΝΑΡΞΗ");
                Get<TextBlock>("GoSub").Text = mode == Mode.Send ? L.T("show the QR and wait for the phone|δείξε το QR και περίμενε το κινητό") : L.T("show the QR so the phone can send|δείξε το QR για να στείλει το κινητό");
                Get<TextBlock>("Url").Text = "";
                Get<TextBlock>("Url").Visibility = Visibility.Collapsed;
                Get<TextBlock>("Where").Text = addresses.Count == 0 ? L.T("No local address yet.|Καμία τοπική διεύθυνση ακόμα.") : L.F("This PC: {0}|Αυτό το PC: {0}", addresses[Math.Min(addressAt, addresses.Count - 1)]);
                Get<Button>("Copy").Visibility = Visibility.Collapsed;
                Get<Button>("NextIp").Visibility = addresses.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                Get<Meter>("Meter").Level = 0;
                Get<TextBlock>("Moved").Text = "";
            }
            Get<TextBlock>("Help").Text = L.T("Only the local network. The other device must be on the same Wi-Fi. If the page does not open there, allow Missile-Ing in the Windows firewall, including public networks.|Μόνο τοπικό δίκτυο. Η άλλη συσκευή πρέπει να είναι στο ίδιο Wi-Fi. Αν η σελίδα δεν ανοίγει εκεί, επίτρεψε το Missile-Ing στο τείχος των Windows, και στα δημόσια δίκτυα.");
            RefreshLists();
        }

        void RefreshLists()
        {
            rows.Clear();
            phone.Clear();
            bool showPage = (net.Live || demo) && mode == Mode.Send && (demo || picked.Count > 0);
            Get<ItemsControl>("Phone").Visibility = showPage ? Visibility.Visible : Visibility.Collapsed;
            if (demo && mode == Mode.Send)
            {
                phone.Add(new FileRow { Name = "holiday.mp4", Size = "84.2 MB", Status = L.T("Download video|Κατέβασε βίντεο") });
                phone.Add(new FileRow { Name = "notes.pdf", Size = "1.1 MB", Status = L.T("Download file|Κατέβασε αρχείο") });
            }
            else if (net.Live && mode == Mode.Send)
            {
                foreach (string path in picked)
                {
                    FileInfo info = new FileInfo(path);
                    phone.Add(new FileRow { Name = info.Name, Size = info.Exists ? Net.SizeText(info.Length) : "", Status = Net.Action(info.Name) });
                }
            }
            if (demo && mode == Mode.Send)
            {
                rows.Add(new FileRow { Name = "holiday.mp4", Size = "84.2 MB", Status = L.T("Ready|Έτοιμο") });
                rows.Add(new FileRow { Name = "notes.pdf", Size = "1.1 MB", Status = L.T("Ready|Έτοιμο") });
                return;
            }
            if (mode == Mode.Send)
            {
                foreach (string path in picked)
                {
                    FileInfo info = new FileInfo(path);
                    rows.Add(new FileRow { Name = info.Name, Path = path, Size = info.Exists ? Net.SizeText(info.Length) : "", Status = info.Exists ? L.T("Ready|Έτοιμο") : L.T("Missing|Λείπει") });
                }
            }
            else
            {
                List<DoneFile> got;
                lock (net) { got = net.Received.ToList(); }
                foreach (DoneFile f in got)
                    rows.Add(new FileRow { Name = f.Name, Path = f.Path, Size = Net.SizeText(f.Size), Status = L.T("Saved|Αποθηκεύτηκε") });
            }
        }

        void FillDemo()
        {
            mode = Mode.Send;
            picked.AddRange(new[] { @"C:\Demo\holiday.mp4", @"C:\Demo\notes.pdf" });
        }

        void ShowDemo()
        {
            string url = "http://192.168.1.20:17890/a1b2c3d4e5f60718";
            Get<QrView>("Qr").Show(Qr.Encode(url));
            Get<TextBlock>("Headline").Text = L.T("SENDING|ΣΤΕΛΝΕΙ");
            Get<TextBlock>("Message").Text = L.T("The phone opens this page. Tap Download.|Το κινητό ανοίγει αυτή τη σελίδα. Πάτα Κατέβασε.");
            Get<TextBlock>("GoHead").Text = L.T("STOP|ΣΤΟΠ");
            Get<TextBlock>("GoSub").Text = L.T("and close the local link|και κλείσιμο της τοπικής σύνδεσης");
            Get<TextBlock>("Url").Text = "";
            Get<TextBlock>("Where").Text = L.T("Open this on the other device, same Wi-Fi.|Άνοιξε αυτό στην άλλη συσκευή, στο ίδιο Wi-Fi.");
            Get<TextBlock>("Url").Visibility = Visibility.Visible;
            Get<TextBlock>("Url").Text = url;
            Get<TextBlock>("Caption").Text = L.T("demo|επίδειξη");
            Get<Meter>("Meter").Level = 0.42;
            Get<TextBlock>("Moved").Text = "35.8 MB / 85.3 MB";
            Get<Button>("Copy").Visibility = Visibility.Visible;
            Get<Button>("Pick").Visibility = Visibility.Collapsed;
        }

        sealed class Owner : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }

        void ChangeFolder()
        {
            using (System.Windows.Forms.FolderBrowserDialog dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = L.T("Where should the files from the phone go?|Πού να πηγαίνουν τα αρχεία από το κινητό;");
                if (Directory.Exists(settings.Folder)) dialog.SelectedPath = settings.Folder;
                if (dialog.ShowDialog(new Owner { Handle = new WindowInteropHelper(W).Handle }) != System.Windows.Forms.DialogResult.OK) return;
                settings.Folder = dialog.SelectedPath;
                settings.Save();
                Refresh();
            }
        }

        void OpenFolder()
        {
            Directory.CreateDirectory(settings.Folder);
            Process.Start("explorer.exe", "\"" + settings.Folder + "\"");
        }
    }
}
