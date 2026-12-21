using LegAid.Api.Abstractions;
using LegAid.Api.Model;

namespace LegAid.Api.Infrastructure.Knowledge;

// Przepisy z pliku przepisy.txt, wczytane raz przy starcie, jeden artykuł = jeden fragment.
// Baza jest mała, więc agent dostaje ją w całości, bez wyszukiwania (ADR-0003); Search też zwraca wszystko.
// Wszystko jest już w pamięci, więc metody asynchroniczne od razu zwracają gotowy wynik (Task.FromResult).
public sealed class FileKnowledgeSource(string path) : IKnowledgeSource
{
    private readonly IReadOnlyList<KnowledgeFragment> _fragments = KnowledgeFileParser.Parse(File.ReadLines(path));

    public IReadOnlyList<KnowledgeFragment> GetAll() => _fragments;

    public Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default) =>
        FindManyAsync([label], cancellationToken);

    public Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KnowledgeFragment>>(
        [
            .. labels.Select(KnowledgeLabel.Normalize).OfType<string>().Distinct()
                .SelectMany(label => _fragments.Where(f => f.Source == label)),
        ]);

    public Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default) =>
        Task.FromResult(_fragments);

    public Task<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>> SearchManyAsync(
        IReadOnlyList<SearchQuery> queries, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>>([.. queries.Select(_ => _fragments)]);
}
