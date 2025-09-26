DirectoryInfo current = null;
ModuleManager man = null;
ITerminal terminal = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
    ? new WinTerminal()
    : new StdTerminal();
LogModule excLog =
    new("ErrorLog", Console.WindowWidth / 2, 0, Console.WindowWidth - Console.WindowWidth / 2, (Console.WindowHeight - 2)/2);

try
{
    if (args.Length > 0 && args[0] is not null && Directory.Exists(args[0]))
        current = new DirectoryInfo(args[0].AsCased());
    current ??= new DirectoryInfo(Directory.GetCurrentDirectory().AsCased());
    const string headerColorString = AnsiEscape.SgrBrightGreenForeGround;
    const string folderColorString = AnsiEscape.SgrCyanForeGround;
    const string fileColorString = AnsiEscape.SgrRedForeGround;
    const int fileNameColumnSize = 40;
    Table fileTable = new(
        new TableSection(typeof(FileSystemInfo),
            new TableColumn(null, fileNameColumnSize, $"{headerColorString}File Name{AnsiEscape.SgrClear}",
                RightPipe: true, CustomFormatter: (x) =>
                {
                    if (x is FileSystemInfo fi)
                    {
                        return (fi.Attributes.HasFlag(FileAttributes.Hidden)
                                   ? null
                                   : AnsiEscape.SgrBrightBold) +
                               (fi is DirectoryInfo ? folderColorString : fileColorString) +
                               fi.Name.Ellipse(fileNameColumnSize) + AnsiEscape.SgrClear;
                    }

                    return x.ToString();
                }),
            new TableColumn(null, 16, $"{headerColorString}Last Change{AnsiEscape.SgrClear}",
                RightPipe: true,
                CustomFormatter: (x) => ((FileSystemInfo) x).LastWriteTime.ToString("yyyy-MM-dd HH:mm")),
            new TableColumn(null, 10, $"{headerColorString}Size{AnsiEscape.SgrClear}", RightPipe: true,
                CustomFormatter: x => (x as FileInfo)?.Length.AsMemoryString() ?? string.Empty)
        )
    );

    int consoleWidth = Console.WindowWidth;
    int sidebarWidth = (int)(consoleWidth / 5.5);
    int mainWidth = consoleWidth - sidebarWidth;
    int consoleHeight = Console.WindowHeight;
    const int taskbarHeight = 2;
    int mainHeight = consoleHeight - taskbarHeight;
    FillOrder sortOrder = FillOrder.Name;

    ButtonModule backButton = new("TOPARENT", mainWidth, 0, sidebarWidth / 3, 3, "<<") {DisplayName = ""};
    StandardInputModule locJumper = new("Jump to...", mainWidth + backButton.Width, 0, sidebarWidth - backButton.Width, 3);
    ButtonModule sortButton = new("SORT", mainWidth, 6, sidebarWidth / 2, 3, "Sort")
        {DisplayName = sortOrder.ToString()};
    
    
    
    TaskBarModule bar = new("NIU", 0, mainHeight, mainWidth, taskbarHeight, 15);
    ProgressBarModule progress = new("Inactive", mainWidth, mainHeight - 3, sidebarWidth, 3, 1L);
    ToggleModule hiddenFileToggle =
        new("Hidden Files", mainWidth + sortButton.Width, sortButton.Y, sidebarWidth - sortButton.Width, 3, false, "Show", "Hide");
    ButtonModule inDepthReportButton =
        new("INDEPTHREPORT", mainWidth, 3, backButton.Width, 3, "IDFR") {DisplayName = ""};
    int toasterHeight = mainHeight - 15;
    ToastNotificationModule toasterModule =
        new("TOASTER", mainWidth, mainHeight - 3 - toasterHeight, sidebarWidth, toasterHeight, TimeSpan
            .FromSeconds(3));
    TextLineModule stats = new("Stats", mainWidth, mainHeight, sidebarWidth, 2);
    
    StandardInputModule findBox = new("Find...", mainWidth + inDepthReportButton.Width, inDepthReportButton.Y, sidebarWidth - inDepthReportButton.Width, 3);
    StandardInputModule findNameBox = new("Find Name...", mainWidth, hiddenFileToggle.Y + 3, sidebarWidth, 3);
    stats.MouseInputReceived += (s, e)=>{
	var cl = e.InputState as ClickInputState;
	if(cl is null) return;
	if(cl.MouseCoordinates.Y - ((s as BaseModule)?.Y ?? 0) == 1){
	    toasterModule.SendNotification("Collecting", "Reducing Mem alloc");
	    toasterModule.CheckToasts();
	    GC.Collect();
	}
    };
    Process cProc = Process.GetCurrentProcess();
    SetStats();
    int sortTypes = Enum.GetValues(typeof(FillOrder)).Length;
    TableModule viewerModule = null;
    FileSystemWatcher watcher = new(current.FullName);
    watcher.Renamed += WatcherHandler;
    watcher.Deleted += WatcherHandler;
    watcher.Created += WatcherHandler;
    watcher.EnableRaisingEvents = true;
    //var enOpt = new EnumerationOptions(){ReturnSpecialDirectories = true};
    locJumper.LineEntered += (s, e) => {
	if(e.Line is ".") return;
	if(e.Line is "..") {
	    OpenDir(current.Parent ?? current);
	    return;
	}
        FileSystemInfo rel;
	var el = e.Line.ToLower();
        
	if(current is not null && !el.Contains('\\') && !el.Contains('/') && (rel = current.EnumerateFileSystemInfos(el).FirstOrDefault()) is not null){
	    Open(rel);
	}
	else if(File.Exists(e.Line))
        {
            string fp = Path.GetFullPath(e.Line.AsCased());
            Open(new FileInfo(fp));
        }
        else if(Directory.Exists(e.Line) && (el.Contains('\\') || el.Contains('/')))
        {
            string fp = Path.GetFullPath(e.Line.AsCased());
            OpenDir(new(fp));
        }
	
        else
        {
            toasterModule.SendNotification("Error", "File or directory couldn't be found");
            toasterModule.CheckToasts();
        }
    };
    

    void WatcherHandler(object sender, FileSystemEventArgs eventArgs)
    {
        RenamedEventArgs rea = eventArgs as RenamedEventArgs;
        string message = (rea?.OldName ?? eventArgs.Name) + " " + eventArgs.ChangeType.ToString().ToLower() +
                         (rea is not null ? " to " + rea.Name : null);
        toasterModule.SendNotification("File System Event", message);
        toasterModule.CheckToasts();
        FillTable(current, sortOrder);
        viewerModule.RefreshLineCache();
        viewerModule.WriteOutput();
    }

    FillTable(current, sortOrder);
    viewerModule = new("FILES", 0, 0, mainWidth, mainHeight, fileTable) {DisplayName = current.ToString()};
    backButton.Clicked += (s, e) => { Back(); };
    

    hiddenFileToggle.ToggleFlipped += (s, e) =>
    {
        FillTable(current, sortOrder);
        viewerModule.RefreshLineCache();
        viewerModule.WriteOutput();
    };
    sortButton.Clicked += (s, e) =>
    {
        FillTable(current, (sortOrder = (FillOrder) ((((int) sortOrder) + 1) % sortTypes)));
        sortButton.DisplayName = sortOrder.ToString();
        viewerModule.RefreshLineCache();
        viewerModule.WriteOutput();
        sortButton.WriteOutput();
    };
    inDepthReportButton.Clicked += (s, e) => { _=Task.Run(()=>InDepthReport(current)); };
    inDepthReportButton.RightClicked += (s, e) => { _=Task.Run(()=>IdrFile(current)); };
    viewerModule.MouseInputReceived += (s, e) =>
    {
        if (e.InputState is not ClickInputState cis || cis.MouseCoordinates.Y != viewerModule.Y) return;
        var coords = cis.MouseCoordinates;
        int relX = coords.X - 1 - viewerModule.X;
        if (relX >= current.FullName.Length) return;
        int lio = current.FullName.IndexOfAny(new[] {'\\', '/'}, relX);
        string cutPath = null;
        if (lio > -1)
        {
            cutPath = current.FullName.Substring(0, lio); 
            if (cutPath == string.Empty) cutPath = "/";
            if (cutPath.EndsWith(':')) cutPath += "\\";
            current = new(cutPath.AsCased());
        }
        else if(current.FullName.LastIndexOfAny(new[]{'\\', '/'}, relX) == -1)
        {
            current = new(current.FullName.Substring(0, current.FullName.IndexOfAny(new[] {'\\', '/'}) + 1));
            
        }
        else
        {
            return;
        }
        sortOrder = FillOrder.Name;
        FillTable(current, sortOrder);
        man?.SetWindowTitle($"FV: {current.Name}");
        viewerModule.SelectedLine = 0;
        viewerModule.RefreshLineCache();
        viewerModule.DisplayName = current.ToString();
        viewerModule.WriteOutput();
        sortButton.DisplayName = sortOrder.ToString();
        sortButton.WriteOutput();
    };
    viewerModule.RowClicked += (s, e) => { RowSelected(e.RowObjs); };
    viewerModule.KeyEntered += (s, e) =>
    {
        if (e.KeyInfo is null) return;
        switch (e.KeyInfo.Value.Key)
        {
            case ConsoleKey.RightArrow:
                object[] objs = viewerModule.SelectedRowObjs;
                if (objs is null) return;
                RowSelected(viewerModule.SelectedRowObjs);
                break;
            case ConsoleKey.LeftArrow:
                Back();
                break;
            case ConsoleKey.Delete:
                object obj = viewerModule.SelectedRowObjs?[0];
                if(obj is null) return;
                if(obj is FileInfo fi) fi.Delete();
                if(obj is DirectoryInfo di) di.Delete(true);
                FillTable(current, sortOrder);
                viewerModule.RefreshLineCache();
                    viewerModule.WriteOutput();
                break;
        }
    };

    
    viewerModule.RowRightClicked += (s, e) =>
    {
        if (e.RowObjs.Length == 0 || e.RowObjs[0] is not FileSystemInfo di) return;
        System.Diagnostics.ProcessStartInfo pi;
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices
            .OSPlatform.Linux))
        {
            pi = new("/bin/bash");
            pi.Arguments = $"xdg-open \"{di.FullName}\"";
            pi.UseShellExecute = false;
            System.Diagnostics.Process.Start(pi);
        }

        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices
            .OSPlatform.Windows))
        {
            pi = new("explorer.exe");
            pi.Arguments = di.FullName;
            pi.UseShellExecute = false;
            System.Diagnostics.Process.Start(pi);
        }

        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices
            .OSPlatform.OSX))
        {
        }
    };
    man = new ModuleManager(terminal);
    man.SetWindowTitle($"FV: {current.Name}");
    
    ModulePage settingsPage = new("Settings");
    var dInfos = DriveInfo.GetDrives().Where(x=>x.IsReady).ToArray();
    if (dInfos.Length > 0)
    {
        int dInfosMaxNameLen = Math.Max(dInfos.Max(x => x.Name.Length), 4);
        int dInfosVolumeLabelsMaxLen = Math.Max(dInfos.Max(x => x.VolumeLabel?.Length ?? 0), 5);
        var availables = dInfos.Select(x => x.AvailableFreeSpace.AsMemoryString()).ToArray();
        var maxes = dInfos.Select(x => x.TotalSize.AsMemoryString()).ToArray();
        int maxesMaxLen = Math.Max(maxes.Max(x => x.Length), 5);
        int availablesMaxLen = Math.Max(availables.Max(x => x.Length), 4);
        Table driveTable = new Table(
            new TableSection(
                typeof(DriveInfo),
                new TableColumn("Name", dInfosMaxNameLen, RightPipe: true),
                new TableColumn("VolumeLabel", dInfosVolumeLabelsMaxLen, "Label", RightPipe: true)
            ),
            new TableSection(
                typeof(string),
                new TableColumn(null, availablesMaxLen, "Ava.", RightPipe: true)
            ),
            new TableSection(
                typeof(string),
                new TableColumn(null, maxesMaxLen, "Total")
            )
        );
        for (int i = 0; i < dInfos.Length; ++i)
        {
            driveTable.AddRow(dInfos[i], availables[i], maxes[i]);
        }

        TableModule driveTableModule = new TableModule("Drives", 0, 0,
            Console.WindowWidth / 2, mainHeight, driveTable);
        driveTableModule.RowClicked += (s, e) =>
        {
            var rd = (e.RowObjs[0] as DriveInfo)?.RootDirectory;
            if (rd is null) return;
            current = rd;
            man?.SetWindowTitle($"FV: {current.Name}", true);
            FillTable(current, sortOrder);
            viewerModule.SelectedLine = 0;
            viewerModule.RefreshLineCache();
            viewerModule.DisplayName = current.ToString();
        };
        settingsPage.Add(driveTableModule);
    }

    var driveModule = settingsPage["Drives"];
    settingsPage.Add(excLog);
    settingsPage.Add(bar);
    settingsPage.Add(toasterModule);
    findBox.LineEntered+=(s, e)=>{
        _=Task.Run(()=>FindReport(e.Line, current));
    };
    findNameBox.LineEntered+=(s, e)=>{
        _=Task.Run(()=>FindNameReport(e.Line, current));
    };
    man.Add(new ModulePage("FileViewer")
    {
        viewerModule, backButton, locJumper, sortButton, hiddenFileToggle, inDepthReportButton, findBox, findNameBox, stats, bar,
        toasterModule, progress
    });
    
    man.Add(settingsPage);
    
    man.RefreshAll(false);
    toasterModule.CheckToasts();
    PeriodicTimer pt = new(TimeSpan.FromMilliseconds(250));
    
    while(true){
        await pt.WaitForNextTickAsync();
        SetStats();
        stats.WriteOutput();
    }
    
    void SetMemStat(long mem){
        stats[1] = AnsiEscape.AsciiMode + "-CProcM: " + mem.AsMemoryString();
    }
    void SetTimeStat(DateTime time){
        stats[0] = time.ToString("-hh:mm:ss tt");
    }

    void SetStats()
    {
        cProc.Refresh();
        SetTimeStat(DateTime.Now);
        SetMemStat(cProc.PrivateMemorySize64);
    }
    
    void Back()
    {
        if (current.Parent is not DirectoryInfo parent) return;
        
        sortOrder = FillOrder.Name;
        current = parent;
        FillTable(current, sortOrder);
        man?.SetWindowTitle($"FV: {current.Name}");
        viewerModule.SelectedLine = 0;
        viewerModule.RefreshLineCache();
        viewerModule.DisplayName = current.ToString();
        viewerModule.WriteOutput();
        sortButton.DisplayName = sortOrder.ToString();
        sortButton.WriteOutput();
    
    }
    void Open(FileSystemInfo fi)
    {
	if(fi is DirectoryInfo di){OpenDir(di);return;}
        int lineCount = 0;
        FileStream fileStream = null;
        StreamReader sr = null;
        try
        {
            fileStream = (fi as FileInfo)!.OpenRead();
            sr = new(fileStream);
            progress.Max = fileStream.Length;
            progress.DisplayName = fi.Name;
            progress.Current = 0;
            progress.WriteOutput();
        }
        catch (IOException)
        {
            toasterModule.SendNotification("File Read Error",
                "Couldn't read file: " + fi.Name + " (" + fi.FullName + ")");
            toasterModule.CheckToasts();
            return;
        }

        LogModule fileView = new("FILEVIEWER", 0, 0, mainWidth, mainHeight)
        {
            TopDown = true,
            DisplayName = AnsiEscape.SgrWhiteBackGround + AnsiEscape.SgrBlackForeGround + "LINE#" +
                          AnsiEscape.SgrClear + "|" + AnsiEscape.SgrBrightRedForeGround +
                          AnsiEscape.Underline(fi.Name.PadToDivisible(mainWidth - 8)) + AnsiEscape.SgrClear
        };
        try
        {
            while (!sr.EndOfStream)
            {
                lineCount++;
                string lineCountString = lineCount.AsLineNumber(5);
                string line = sr.ReadLine();
                if (line is null) break;
                progress.Current = fileStream.Position;
                progress.QuickWriteOutput();
                string[] lines = line.Replace("\r\n", "\n").Replace("\t", "        ")
                    .SplitOnLength(mainWidth - 8);
                if (lines.Length == 0)
                {
                    fileView.AddText(lineCountString + "|" + string.Empty);
                    continue;
                }

                fileView.AddText(lineCountString + "|" + lines[0]);
                if (lines.Length == 1) continue;
                for (int i = 1; i < lines.Length; i++)
                {
                    fileView.AddText(AnsiEscape.SgrBrightBlackForeGround + "|||||" + AnsiEscape.SgrClear +
                                     "|" + lines[i]);
                }
            }

            fileView.ScrollTo(int.MaxValue);
        }
        catch (Exception ex)
        {
            toasterModule.SendNotification(ex.Message, ex.ToString());
        }
        finally
        {
            sr.Close();
            sr.Dispose();
        }

        ButtonModule scrollToTop = new("SCROLLTOTOP", mainWidth, 0, sidebarWidth, 3, "↑↑To Top")
            {DisplayName = ""};
        scrollToTop.Clicked += (s, e) => { fileView.ScrollTo(int.MaxValue); };
        ButtonModule scrollToBottom = new("SCROLLTOBOTTOM", mainWidth, 3, sidebarWidth, 3, "↓↓To Bottom")
            {DisplayName = ""};
        ButtonModule close = new("CLOSE", mainWidth, 6, sidebarWidth, 3, "Close")
            {DisplayName = ""};
            
        scrollToBottom.Clicked += (s, e) => { fileView.ScrollTo(0); };

        int toastsHeight = Math.Min(mainHeight - 9, 6);
        ToastNotificationModule toasts =
            new("Toasts", mainWidth, mainHeight - toastsHeight, sidebarWidth, toastsHeight, TimeSpan
                .FromSeconds(3));

        ModulePage page = new(fi.Name) {fileView, scrollToTop, scrollToBottom, close, bar, progress, toasts};
        close.Clicked+=(s, e)=>{
            man.ToPage(0);
            man.Remove(page);
            page = null;
            bar.WriteOutput();
        };
        man?.Add(page);
        bar.WriteOutput();
        progress.Current = 0;
        progress.DisplayName = null;
        progress.WriteOutput();
    }

    void OpenDir(DirectoryInfo di)
    {
        sortOrder = FillOrder.Name;
        sortButton.DisplayName = sortOrder.ToString();
        sortButton.WriteOutput();
        current = di;
        FillTable(current, sortOrder);
        man?.SetWindowTitle($"FV: {current.Name}");
        viewerModule.SelectedLine = 0;
        viewerModule.RefreshLineCache();
        viewerModule.DisplayName = current.ToString();
        viewerModule.WriteOutput();
    }

    void RowSelected(object[] rowObjs)
    {
        FileSystemInfo linked = (rowObjs[0] as FileSystemInfo)?.ResolveLinkTarget(true);
        if (linked is FileInfo fli)
        {
            Open(fli);
            return;
        }

        if (linked is DirectoryInfo ldi)
        {
            OpenDir(ldi);
            return;
        }

        if (rowObjs[0] is DirectoryInfo di)
        {
            OpenDir(di);
        }
        else if (rowObjs[0] is FileInfo fi)
        {
            Open(fi);
        }
    }

    bool FillTable(DirectoryInfo parent, FillOrder fillOrder)
    {
        watcher.Path = parent.FullName;
        fileTable.ClearRows();
        viewerModule?.ScrollTo(0);
        var fsis = parent.EnumerateFileSystemInfos().Where(x =>
            hiddenFileToggle.Enabled || !x.Attributes.HasFlag(FileAttributes.Hidden));
        var enumerable = fillOrder switch
        {
            FillOrder.Name => fsis.OrderBy(x => x.Name),
            FillOrder.NameDescending => fsis.OrderByDescending(x => x.Name),
            FillOrder.Size => fsis.OrderBy(x => ((x as FileInfo)?.Length ?? 0L)),
            FillOrder.SizeDescending => fsis.OrderByDescending(x => ((x as FileInfo)?.Length ?? 0L)),
            FillOrder.LastWriteTime => fsis.OrderBy(x => x.LastWriteTime.Ticks),
            FillOrder.LastWriteTimeDescending => fsis.OrderByDescending(x => x.LastWriteTime.Ticks),
            _ => fsis
        };
        foreach (var fsi in enumerable)
        {
            fileTable.AddRow(fsi);
        }

        return fileTable.RowCount != 0;
    }

    void IdrFile(DirectoryInfo reported)
    {
        progress.DisplayName = "IDR";
        progress.WriteOutput();
        toasterModule.SendNotification("Folder Reporter",
            $"Processing directory \"{reported.Name}\" and outputting to file");
        toasterModule.CheckToasts();
        ModulePage report = new("IDFR: " + reported.Name);
        LogModule reportModule =
            new("In Depth Folder Report: " + reported.ToString(), 0, 0, consoleWidth, mainHeight);
        Dictionary<string, long> ls = new();
        Queue<DirectoryInfo> ds = new();
        List<DirectoryInfo> fdl = new();
        ds.Enqueue(reported);
        long collected = 1;
        long processed = 0;
        while (ds.Count > 0)
        {
            var c = ds.Dequeue();
            ++processed;
            try
            {
                foreach (var d in c.EnumerateDirectories())
                {
                    ++collected;
                    ds.Enqueue(d);
                }
                long folderFileSize = c.EnumerateFiles().Sum(f => Math.Max(f.Length, 4096L));
                
                ls.Add(c.ToString(), folderFileSize);
                fdl.Add(c);
                progress.Current = processed;
                progress.Max = collected;
                progress.QuickWriteOutput();
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
        }

        for (int i = fdl.Count - 1; i >= 0; --i)
        {
            var d = fdl[i];
            if(d.Parent is null) continue;
            string parentString = d.Parent.ToString();
            if (ls.TryGetValue(parentString, out long size))
                ls[parentString] = size + ls[d.ToString()];
        }

        DirectoryInfo outputParent = new("C:\\IDFRS");
        outputParent.Create();
        FileInfo outputFile = new($"{outputParent.FullName}\\{reported.Name.Remove('\\')}{DateTime.Now:---yyyy-MM-dd--HH-mm-ss}.txt");
        var sw = outputFile.CreateText();
        foreach (var kvp in ls.OrderByDescending(x => x.Value).Where(x => x.Value != 0))
        {
            sw.WriteLine(kvp.Key + ": " + kvp.Value.AsMemoryString());
        }
        sw.Close();
        toasterModule.SendNotification("IDFR done", $"Dir and subdirs processed, output log @ {outputFile.FullName}");
        toasterModule.CheckToasts();
        man?.RingBell(true);
        progress.DisplayName = null;
    }
    void FindNameReport(string s, DirectoryInfo toSearch){
	try{
	Queue<DirectoryInfo> dirs = new();
	dirs.Enqueue(toSearch);
	LogModule results = new(Guid.NewGuid().ToString(), 0, 0, mainWidth, mainHeight){DisplayName = $"Find Results: \"{s}\"",TopDown = true};
        var page = new ModulePage("FindReport"){results, progress, bar};
        man.Add(page);
        int starIdx = s.IndexOf('*');
        string beforeStar = s.Substring(0, starIdx);
        string afterStar = s.Substring(starIdx + 1);
        Func<string, bool> matcher = starIdx < 0 ? 
              (string name) => name.Contains(s)
            : (
              starIdx == 0 ?
              (string name) => name.EndsWith(afterStar)
            : (
              starIdx == s.Length - 1 ?
              (string name) => name.StartsWith(beforeStar)
            : (string name) => name.StartsWith(beforeStar) && name.EndsWith(afterStar)
            )
            );
        man.RefreshAll(false);
	long current = 0;
	long max = 1;
	while(dirs.Count > 0){
	    progress.DisplayName = "Name Search";
	    progress.WriteOutput();
	    DirectoryInfo dir = dirs.Dequeue();
	    IEnumerable<FileSystemInfo> fsis;
	    try{
		fsis = dir.EnumerateFileSystemInfos();
	    }catch(Exception e){continue;}
            
	    foreach(FileSystemInfo fsi in fsis){
		if(matcher(fsi.Name)){
		    results.AddText(AnsiEscape.SgrRedForeGround + fsi.FullName + AnsiEscape.SgrClear); results.WriteOutput();}
		if(fsi is DirectoryInfo di){
		    dirs.Enqueue(di);
		    ++max;
		}
		
		progress.Current = current;
		progress.Max = max;
		progress.QuickWriteOutput();
	    }
	    ++current;
	}
	progress.Max = 1;
	progress.Current = 0;
	progress.DisplayName = null;
	progress.WriteOutput();
	}catch(Exception e){terminal.QuitApp(e);}
    }
    void FindReport(string s, DirectoryInfo toSearch){
        List<FileInfo> files = new();
        Queue<DirectoryInfo> dirs = new();
        dirs.Enqueue(toSearch);
        LogModule lm = new(Guid.NewGuid().ToString(), 0, 0, mainWidth, mainHeight){DisplayName = $"Find Results: \"{s}\"",TopDown = true};
        ButtonModule close = new("Close"+lm.Title, lm.Width, lm.Y, sidebarWidth, 3, "Close"){DisplayName = ""};
        
        progress.DisplayName = "Collecting...";
        progress.WriteOutput();
        while(dirs.Count > 0){
            DirectoryInfo curDir = dirs.Dequeue();
            foreach(var d in curDir.EnumerateFileSystemInfos()){
                if(d is DirectoryInfo di && di.Name is not ("bin" or "obj" or ".idea")) dirs.Enqueue(di);
                if(d is FileInfo fi && (fi.Extension is not (".dll" or ".com" or ".exe"))) files.Add(fi);
            }
        }
        progress.DisplayName = "Processing...";
        progress.WriteOutput();
        progress.Max = files.Count;
        progress.Current = 0;
        var page = new ModulePage("FindReport"){lm, close, progress, bar};
        man.Add(page);
        close.Clicked+=(s, e)=>{
            man.ToPage(0);
            man.Remove(page);
            bar.WriteOutput();
        };
        man.RefreshAll(false);
        foreach(var f in files){
            progress.Current++;
            progress.QuickWriteOutput();
            var lines = File.ReadAllLines(f.FullName);
	    int nameMatch = f.Name.IndexOf(s);
	    if(nameMatch != -1){
		lm.AddText(f.Name[..nameMatch] + AnsiEscape.SgrBrightRedForeGround + s + AnsiEscape.SgrClear + f.Name[(nameMatch+s.Length)..] + "\n- " + f.FullName);
		lm.WriteOutput();
            }
            foreach(var match in lines.Select<string, (int StartIndex, int LineIndex)>((x, i)=>(x.IndexOf(s), i)).Where(x=>x.StartIndex is not -1)){
                string line = lines[match.LineIndex];
                lm.AddText(f.FullName + ":" + match.LineIndex);
                lm.AddText(line[..match.StartIndex] + AnsiEscape.SgrBrightRedForeGround + s + AnsiEscape.SgrClear + line[(match.StartIndex+s.Length)..]);
                 lm.WriteOutput();
            }
        }
        progress.Current = 0;
        progress.Max = 1;
        progress.DisplayName = null;
        progress.WriteOutput();
    }
    void InDepthReport(DirectoryInfo reported)
    {
        try
        {
            progress.DisplayName = "IDR";
            progress.WriteOutput();
            toasterModule.SendNotification("Folder Reporter",
                $"Processing directory \"{reported.Name}\"");
            toasterModule.CheckToasts();
            ModulePage report = new("IDFR: " + reported.Name);
            LogModule reportModule =
                new("In Depth Folder Report: " + reported.ToString(), 0, 0, consoleWidth, mainHeight);
            Dictionary<string, long> ls = new();
            Queue<DirectoryInfo> ds = new();
            List<DirectoryInfo> fdl = new();
            ds.Enqueue(reported);
            long collected = 1;
            long processed = 0;

            while (ds.Count > 0)
            {
                var c = ds.Dequeue();
                ++processed;
                try
                {
                    foreach (var d in c.EnumerateDirectories())
                    {
                        ++collected;
                        ds.Enqueue(d);
                    }
                    long folderFileSize = c.EnumerateFiles().Sum(f => Math.Max(f.Length, 4096L));
                
                    ls.Add(c.ToString(), folderFileSize);
                    fdl.Add(c);
                    progress.Current = processed;
                    progress.Max = collected;
                    progress.QuickWriteOutput();
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }
            }

            progress.DisplayName = "Passing up";
            progress.Current = 0;
            progress.Max = fdl.Count;
            progress.WriteOutput();
            for (int i = fdl.Count - 1; i >= 0; --i)
            {
                var d = fdl[i];
                if(d.Parent is null) continue;
                string parentString = d.Parent.ToString();
                if (ls.TryGetValue(parentString, out long size))
                    ls[parentString] = size + ls[d.ToString()];
            }

            progress.DisplayName = "Displaying";
            progress.Current = 0;
            progress.WriteOutput();
            foreach (var kvp in ls.Where(x=>x.Value != 0).OrderByDescending(x => x.Value))
            {
                reportModule.AddText(kvp.Key + ": " + kvp.Value.AsMemoryString());
                ++progress.Current;
                progress.QuickWriteOutput();
            }

            progress.Current = 0;
            progress.DisplayName = null;
            progress.WriteOutput();
            report.Add(reportModule);
            report.Add(bar);
            man.Add(report);
            bar.WriteOutput();
        }
        catch (Exception e)
        {
            excLog.LogError(new EventId(10, "Error in idfr"), e.ToString());
        }
    }
    
}
catch (Exception e)
{
    terminal.QuitApp(e);
}
        

internal enum FillOrder
{
    Name,
    NameDescending,
    Size,
    SizeDescending,
    LastWriteTime,
    LastWriteTimeDescending
}


public static class ProgExt
{
    [DllImport("kernel32.dll")]
    private static extern uint GetLongPathName(string path, StringBuilder outPath, int bufferSize);

    [DllImport("kernel32.dll")]
    private static extern uint GetShortPathName(string path, StringBuilder outPath, int bufferSize);
    
    public static string AsCased(this string path)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return path;
        
        StringBuilder outPath = new(261);
        GetShortPathName(path, outPath, outPath.Capacity);
        path = outPath.ToString();
        uint retSize = GetLongPathName(path, outPath, outPath.Capacity);
        
        if (retSize == 0) return null;
        
        if (retSize >= outPath.Capacity)
        {
            outPath = new StringBuilder((int) retSize);
            retSize = GetLongPathName(path, outPath, outPath.Capacity);
            outPath[0] = char.ToUpper(outPath[0]);
            return outPath.ToString(0, (int) retSize);
        }

        outPath[0] = char.ToUpper(outPath[0]);
        return outPath.ToString(0, (int) retSize);
    }
    public static string AsMemoryString(this long bytes)
    {
        const long kb = 1024;
        const long mb = 1048576;
        const long gb = 1073741824;
        return bytes switch
        {
            < kb => bytes + " B",
            < mb => (bytes / (double) kb).ToString("N1") + " KB",
            < gb => (bytes / (double) mb).ToString("N1") + " MB",
            _ => (bytes / (double) gb).ToString("N1") + " GB"
        };
    }

    public static DirectoryInfo GetRootDirectoryInfo(this DirectoryInfo dir)
    {
        while (dir.Parent is not null) dir = dir.Parent;
        return dir;
    }
    public static string AsLineNumber(this int line, int padding)
    {
        string lineString = line.ToString();
        if (lineString.Length <= padding)
        {
            return AnsiEscape.SgrBrightBlackForeGround + new string('0', padding - lineString.Length) +
                   AnsiEscape.SgrClear + lineString;
        }

        return lineString.Substring(0, padding);
    }
}