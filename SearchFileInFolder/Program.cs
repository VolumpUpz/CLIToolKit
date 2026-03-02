
using CoreUtils.Configurations;
using CoreUtils.Enums;
using CoreUtils.Extensions;
using CoreUtils.Models;
using CoreUtils.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SearchFileInFolder;
using SearchFileInFolder.Channels;
using SearchFileInFolder.Models;
using SearchFileInFolder.Services;
using System.Collections.Concurrent;
using System.CommandLine;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;

var pathOption = new Option<string>("--path")
    .Required()
    .Description("Folder path to search");

string[] mode = ["regex", "contains"];
var modeOption = new Option<string>("--mode")
    .Required()
    .Description($"Property search: {string.Join(", ", mode)}")
    .WithValidateSetIgnoreCase(mode);


var searchOption = new Option<string>("--search")
    .Required()
    .Description("Search string or regex pattern");


var root = new RootCommand("SearchFileInFolder CLI");

root.Options.Add(pathOption);
root.Options.Add(modeOption);
root.Options.Add(searchOption);



var config = AppConfiguration.Build();

string connectionString = config.GetConnectionString("DefaultConnection") ?? "";

var appSettings = config.GetSection("AppSettings").Get<AppSettings>() ?? new AppSettings();
string[] filterExtensions = appSettings.FilterExtensionFiles.ToArray() ?? Array.Empty<string>();
var extensions = new HashSet<string>(filterExtensions, StringComparer.OrdinalIgnoreCase);

int workerCount = appSettings.ChannelWorker > 0 ? appSettings.ChannelWorker : 4;

root.SetAction(async (parseResult, cancellationToken) =>
{
    using var spinner = new SpinnerService("Searching files...");

    Console.WriteLine();

    string path = parseResult.GetValue(pathOption)!;
    string search = parseResult.GetValue(searchOption)!;
    string mode = parseResult.GetValue(modeOption)!;

    Logger.Info($"Starting search in folder: {path} , Mode:{mode} , search word : {search}");

    try
    {
        if (!Directory.Exists(path))
        {
            throw new DirectoryNotFoundException($"Folder not found: {path}");
        }


        Regex? regex = null;

        if (mode.Equals("regex", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                regex = new Regex(search, RegexOptions.Compiled);
                Console.WriteLine();
                Logger.Info($"Compiled regex pattern: {search}");
            }
            catch (Exception ex)
            {
                throw new ArgumentException($"Invalid regex pattern: {ex.Message}");
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(search))
                throw new ArgumentException("Search string cannot be empty or whitespace.");
        }



        var uniqueDict = new ConcurrentDictionary<(string Path, string FileName, string SearchPattern, int LineNumber), SearchMatchResult>();
        var uniqueErrorDict = new ConcurrentDictionary<(string Path, string FileName, string SearchPattern, int LineNumber), SearchFileResult>();
        spinner.Start();

        var searchMode = mode.Equals("regex", StringComparison.OrdinalIgnoreCase) ? SearchMode.Regex : SearchMode.Contains;

        #region Channel

        //int workerCount = 2;
        Logger.Info($"Using {workerCount} worker(s) for processing files.");

        var fileStreamService = new FileStreamService();
        FileSearchChannel fileSearchChannel = new FileSearchChannel(fileStreamService);
        var channelResults = await fileSearchChannel.SearchFilesAsync(path, searchMode, search, extensions, workerCount, regex, cancellationToken);



        foreach (var r in channelResults)
        {
            if (string.IsNullOrEmpty(r.ErrorMessage))
            {
                uniqueDict.TryAdd((r.Path, r.FileName, r.SearchPattern, r.LineNumber), new SearchMatchResult
                {
                    Path = r.Path,
                    FileName = r.FileName,
                    SearchPattern = r.SearchPattern,
                    LineNumber = r.LineNumber,
                    LineContent = r.LineContent
                });
            }
            else
            {
                uniqueErrorDict.TryAdd((r.Path, r.FileName, r.SearchPattern, r.LineNumber), r);
            }

        }
        #endregion

        #region Database


        if (uniqueDict.Values?.Count > 0)
        {
            string tableName = "search_file_in_folder";

            var sqlService = new SqlService(connectionString);

            await sqlService.CreateTableIfNotExistsAsync(tableName, new Dictionary<string, string>
            {
                { "Path" , "NVARCHAR(1000)"},
                { "FileName", "NVARCHAR(1000)" },
                { "SearchPattern", "NVARCHAR(1000)" },
                { "LineNumber", "INT"},
                { "LineContent", "NVARCHAR(1000)"  }

            }, cancellationToken);

            await sqlService.DeleteAsync(tableName, "SearchPattern", search);

            await sqlService.BulkInsertAsync(tableName, uniqueDict, cancellationToken);

            //foreach (var r in uniqueDict.Values)
            //{
            //    Console.WriteLine($"{r.FileName} => {r.SearchPattern}");s
            //}
            var options = new JsonSerializerOptions
            {
                WriteIndented = true
            };

            string json = JsonSerializer.Serialize(uniqueDict.Values, options);
            Console.WriteLine();
            Logger.Success("Search results:");
            Console.WriteLine();
            Console.WriteLine(json);
            Console.WriteLine();

        }
        else
        {
            Console.WriteLine();
            Logger.Warning("No matches found.");
        }

        if (uniqueErrorDict.Values?.Count > 0)
        {
            var options = new JsonSerializerOptions
            {
                WriteIndented = true
            };

            string json = JsonSerializer.Serialize(uniqueErrorDict.Values, options);
            Console.WriteLine();
            Logger.Error("Search results error:");
            Console.WriteLine();
            Console.WriteLine(json);
            Console.WriteLine();
        }

        #endregion
        await spinner.StopAsync("Search completed.");
        // Logger.Success("Search completed.");
    }
    catch (ArgumentException ex)
    {
        Console.WriteLine();
        Logger.Error($"Input error: {ex.Message}");
    }
    catch (DirectoryNotFoundException ex)
    {
        Console.WriteLine();
        Logger.Error(ex.Message);
    }
    catch (Exception ex)
    {
        Console.WriteLine();
        Logger.Error($"Unexpected error: {ex.Message}");
    }
});

return await root.Parse(args).InvokeAsync(cancellationToken: default);