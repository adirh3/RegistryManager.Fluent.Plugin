using Blast.Core;
using Blast.Core.Interfaces;
using Blast.Core.Objects;
using RegistryManager.Fluent.Plugin;

string term = args.Length > 0 ? args[0] : "speech";

var app = new RegistryManagerSearchApp();
var request = new SearchRequest(term, "registry", SearchType.SearchAll)
{
    DisplayedSearchText = term
};

int index = 0;
await foreach (ISearchResult result in app.SearchAsync(request, CancellationToken.None))
{
    string tagsText = result.Tags is null
        ? "tags=null"
        : "tags=" + string.Join(", ", result.Tags.Select(t =>
            $"{t.Name}={t.Value}(main={t.IsMainSearchTag})"));
    Console.WriteLine($"{++index:000}: {result.ResultType} | {result.ResultName} | {result.Context} | {tagsText}");
}

Console.WriteLine($"TOTAL={index}");
