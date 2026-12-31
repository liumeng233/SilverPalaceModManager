using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace SilverPalaceModManager
{
    /// <summary>Mod 库中一个 Mod 的展示数据。</summary>
    public class ModItem : INotifyPropertyChanged
    {
        private bool _enabled;
        private bool _hasConflict;
        private Brush _thumbBrush;

        public string Name { get; set; }
        public string Dir { get; set; }
        public string Group { get; set; }
        public string Variant { get; set; }
        public string Author { get; set; }
        public string Version { get; set; }
        public string Link { get; set; }
        public string Source { get; set; }
        public string SourceId { get; set; }
        public string Description { get; set; }
        public string TypeLabel { get; set; }
        public string TypeKind { get; set; }
        public string SizeText { get; set; }
        public string AuthorLine { get; set; }
        public string FilesSummary { get; set; }
        public long SizeBytes { get; set; }
        public string PreviewPath { get; set; }
        public ImageSource PreviewImage { get; set; }
        public bool Deployed { get; set; }
        public string ConflictNote { get; set; }
        public long LocalUpdatedUnix { get; set; }

        public event PropertyChangedEventHandler PropertyChanged;

        private static readonly Brush AccentBg = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0xB4, 0x4C)));
        private static readonly Brush AccentFg = Freeze(new SolidColorBrush(Color.FromRgb(0x1A, 0x13, 0x05)));
        private static readonly Brush OffBg = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x0B, 0x0E, 0x15)));
        private static readonly Brush OffFg = Freeze(new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF3)));

        private static Brush Freeze(Brush b)
        {
            b.Freeze();
            return b;
        }

        private void Raise(string name)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }

        public bool IsEnabledMod
        {
            get { return _enabled; }
            set
            {
                if (_enabled == value) return;
                _enabled = value;
                Raise("IsEnabledMod");
                Raise("StatusText");
                Raise("StatusBg");
                Raise("StatusFg");
            }
        }

        public string StatusText
        {
            get { return _enabled ? "已启用" : "已停用"; }
        }

        public Brush StatusBg
        {
            get { return _enabled ? AccentBg : OffBg; }
        }

        public Brush StatusFg
        {
            get { return _enabled ? AccentFg : OffFg; }
        }

        public bool HasConflict
        {
            get { return _hasConflict; }
            set
            {
                if (_hasConflict == value) return;
                _hasConflict = value;
                Raise("HasConflict");
                Raise("ConflictVisibility");
            }
        }

        public Visibility ConflictVisibility
        {
            get { return _hasConflict ? Visibility.Visible : Visibility.Collapsed; }
        }

        public Brush ThumbBrush
        {
            get { return _thumbBrush; }
            set
            {
                _thumbBrush = value;
                Raise("ThumbBrush");
            }
        }
    }

    /// <summary>保存在 exe 同目录 config.json 的状态。</summary>
    public class AppState
    {
        public string GameRoot { get; set; }
        public string LibraryDir { get; set; }
        public string Theme { get; set; }
        public List<string> Enabled { get; set; }
        public double WindowWidth { get; set; }
        public double WindowHeight { get; set; }
        public string NexusApiKey { get; set; }
        public bool PendingUpdate { get; set; }

        public AppState()
        {
            GameRoot = "";
            LibraryDir = "";
            Theme = "dark";
            Enabled = new List<string>();
            WindowWidth = 1380;
            WindowHeight = 846;
            NexusApiKey = "";
            PendingUpdate = false;
        }
    }

    public class DownloadFile
    {
        public string Id { get; set; }
        public string FileName { get; set; }
        public string DisplayText { get; set; }
        public string Version { get; set; }
        public string Url { get; set; }
        public long SizeBytes { get; set; }
        public long AddedUnix { get; set; }
    }

    public class ApplyResult
    {
        public bool Success { get { return string.IsNullOrEmpty(Error); } }
        public string Error { get; set; }
        public int Deployed { get; set; }
        public int RemovedEntries { get; set; }
        public long CopiedBytes { get; set; }
        public double Seconds { get; set; }
        public List<string> DeployedNames { get; set; }

        public ApplyResult()
        {
            Error = "";
            DeployedNames = new List<string>();
        }
    }
}