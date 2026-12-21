using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DBExplorer.Models;
using DBExplorer.Services;
using Microsoft.Win32;

namespace DBExplorer.ViewModels;

public partial class EditableTemplateViewModel : ObservableObject
{
    public int Index { get; }
    public string Id { get; }

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _description;

    [ObservableProperty]
    private string _sqlTemplate;

    [ObservableProperty]
    private string _detectedPlaceholdersDisplay = string.Empty;

    public EditableTemplateViewModel(int index, QueryTemplate source)
    {
        Index = index;
        Id = source.Id;
        _name = source.Name;
        _description = source.Description;
        _sqlTemplate = source.SqlTemplate;
        RefreshPlaceholders();
    }

    partial void OnSqlTemplateChanged(string value) => RefreshPlaceholders();

    private void RefreshPlaceholders()
    {
        var cols = QueryTemplateEngine.ExtractColumnPlaceholders(SqlTemplate);
        DetectedPlaceholdersDisplay = cols.Count == 0
            ? "No column dropdowns detected (add {{ColumnName}} placeholders)"
            : $"Column dropdowns: {string.Join(", ", cols)}";
    }

    public QueryTemplate ToModel() => new()
    {
        Id = Id,
        Name = Name.Trim(),
        Description = Description.Trim(),
        SqlTemplate = SqlTemplate
    };
}

public partial class ConfigViewModel : ObservableObject
{
    public IReadOnlyList<string> AvailableProviders { get; } =
    [
        "Auto",
        "Microsoft.ACE.OLEDB.16.0",
        "Microsoft.ACE.OLEDB.12.0"
    ];

    [ObservableProperty]
    private string _scanRootFolder;

    [ObservableProperty]
    private bool _includeSubfolders;

    [ObservableProperty]
    private string _preferredProvider;

    public ObservableCollection<EditableTemplateViewModel> Templates { get; } = [];

    public ConfigViewModel(AppConfig currentConfig)
    {
        _scanRootFolder = currentConfig.ScanRootFolder;
        _includeSubfolders = currentConfig.IncludeSubfolders;
        _preferredProvider = string.IsNullOrWhiteSpace(currentConfig.PreferredProvider)
            ? "Auto"
            : currentConfig.PreferredProvider;

        var templates = currentConfig.QueryTemplates.Count > 0
            ? currentConfig.QueryTemplates
            : AppConfig.CreateDefaultTemplates();

        for (int i = 0; i < templates.Count; i++)
        {
            Templates.Add(new EditableTemplateViewModel(i + 1, templates[i]));
        }
    }

    [RelayCommand]
    private void BrowseFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Main Folder to Scan for Access (.accdb) Databases",
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(ScanRootFolder) && System.IO.Directory.Exists(ScanRootFolder))
        {
            dialog.InitialDirectory = ScanRootFolder;
        }

        if (dialog.ShowDialog() == true)
        {
            ScanRootFolder = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void ResetTemplatesToDefault()
    {
        Templates.Clear();
        var defaults = AppConfig.CreateDefaultTemplates();
        for (int i = 0; i < defaults.Count; i++)
        {
            Templates.Add(new EditableTemplateViewModel(i + 1, defaults[i]));
        }
    }

    public AppConfig BuildConfig() => new()
    {
        ScanRootFolder = ScanRootFolder.Trim(),
        IncludeSubfolders = IncludeSubfolders,
        PreferredProvider = PreferredProvider,
        QueryTemplates = Templates.Select(t => t.ToModel()).ToList()
    };
}
