using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NpgsqlTypes;
using Pgvector;
using Scraper.Domain.Common;
using Scraper.Domain.Documents;
using Scraper.Domain.Entities;

namespace Scraper.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Crawl> Crawls => Set<Crawl>();
    public DbSet<CrawlUrl> CrawlUrls => Set<CrawlUrl>();
    public DbSet<Page> Pages => Set<Page>();
    public DbSet<PageVersion> PageVersions => Set<PageVersion>();
    public DbSet<PageLink> PageLinks => Set<PageLink>();
    public DbSet<RawPage> RawPages => Set<RawPage>();
    public DbSet<DeadLetterJob> DeadLetterJobs => Set<DeadLetterJob>();
    public DbSet<PageChunk> PageChunks => Set<PageChunk>();
    public DbSet<ChunkEmbedding> ChunkEmbeddings => Set<ChunkEmbedding>();
    public DbSet<KgNode> KgNodes => Set<KgNode>();
    public DbSet<KgAlias> KgAliases => Set<KgAlias>();
    public DbSet<KgEdge> KgEdges => Set<KgEdge>();
    public DbSet<KgEvidence> KgEvidence => Set<KgEvidence>();
    public DbSet<KgMergeLog> KgMergeLog => Set<KgMergeLog>();
    public DbSet<KgExtractionLog> KgExtractionLog => Set<KgExtractionLog>();
    public DbSet<AiCacheEntry> AiCache => Set<AiCacheEntry>();
    public DbSet<AiUsage> AiUsages => Set<AiUsage>();
    public DbSet<AiDeadLetter> AiDeadLetters => Set<AiDeadLetter>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<DateTimeOffset>().HaveColumnType("timestamptz");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(b =>
        {
            b.HasIndex(u => u.Email).IsUnique();
            b.Property(u => u.Email).HasMaxLength(320);
        });

        modelBuilder.Entity<RefreshToken>(b =>
        {
            b.HasIndex(t => t.TokenHash).IsUnique();
            b.Property(t => t.TokenHash).HasMaxLength(64);
            b.Property(t => t.ReplacedByHash).HasMaxLength(64);
            b.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Crawl>(b =>
        {
            b.Property(c => c.SiteKey).HasMaxLength(100);
            b.HasIndex(c => new { c.SiteKey, c.Status });
            b.HasIndex(c => c.StartedAt);
        });

        modelBuilder.Entity<CrawlUrl>(b =>
        {
            b.HasKey(u => new { u.CrawlId, u.UrlHash });
            b.Property(u => u.UrlHash).HasMaxLength(64);
            b.HasIndex(u => new { u.CrawlId, u.Status });
            b.HasIndex(u => u.UpdatedAt);
            b.HasOne<Crawl>().WithMany().HasForeignKey(u => u.CrawlId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Page>(b =>
        {
            b.Property(p => p.SiteKey).HasMaxLength(100);
            b.Property(p => p.UrlHash).HasMaxLength(64);
            b.Property(p => p.ContentHash).HasMaxLength(64);
            b.HasIndex(p => new { p.SiteKey, p.UrlHash }).IsUnique();
            b.HasIndex(p => new { p.SiteKey, p.Status });
            b.HasIndex(p => p.UrlHash);
            // Optimistic concurrency on PostgreSQL's system column: two workers updating the same page conflict.
            b.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        });

        modelBuilder.Entity<PageVersion>(b =>
        {
            b.HasIndex(v => new { v.PageId, v.VersionNo }).IsUnique();
            b.HasIndex(v => v.CrawledAt);
            b.Property(v => v.ContentHash).HasMaxLength(64);

            var blocksConverter = new ValueConverter<IReadOnlyList<ContentBlock>, string>(
                v => JsonSerializer.Serialize(v, Json),
                v => JsonSerializer.Deserialize<List<ContentBlock>>(v, Json) ?? new List<ContentBlock>());
            var blocksComparer = new ValueComparer<IReadOnlyList<ContentBlock>>(
                (a, c) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(c, Json),
                v => JsonSerializer.Serialize(v, Json).GetHashCode(),
                v => JsonSerializer.Deserialize<List<ContentBlock>>(JsonSerializer.Serialize(v, Json), Json)!);
            b.Property(v => v.Blocks).HasConversion(blocksConverter, blocksComparer).HasColumnType("jsonb");

            var fieldsConverter = new ValueConverter<IReadOnlyDictionary<string, string>, string>(
                v => JsonSerializer.Serialize(v, Json),
                v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, Json) ?? new Dictionary<string, string>());
            var fieldsComparer = new ValueComparer<IReadOnlyDictionary<string, string>>(
                (a, c) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(c, Json),
                v => JsonSerializer.Serialize(v, Json).GetHashCode(),
                v => JsonSerializer.Deserialize<Dictionary<string, string>>(JsonSerializer.Serialize(v, Json), Json)!);
            b.Property(v => v.Fields).HasConversion(fieldsConverter, fieldsComparer).HasColumnType("jsonb");

            // Full-text index: title weighs more than body. A generated column keeps it in step with the text for free.
            b.Property<NpgsqlTsVector>("SearchVector")
                .HasComputedColumnSql(
                    "setweight(to_tsvector('english', coalesce(title, '')), 'A') || " +
                    "setweight(to_tsvector('english', coalesce(plain_text, '')), 'B')",
                    stored: true);
            b.HasIndex("SearchVector").HasMethod("GIN");

            b.HasOne<Page>().WithMany().HasForeignKey(v => v.PageId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(v => v.Links).WithOne().HasForeignKey(l => l.PageVersionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PageLink>(b =>
        {
            b.Property(l => l.TargetUrlHash).HasMaxLength(64);
            b.HasIndex(l => l.PageVersionId);
            b.HasIndex(l => l.TargetUrlHash);
        });

        modelBuilder.Entity<RawPage>(b =>
        {
            b.Property(r => r.UrlHash).HasMaxLength(64);
            b.Property(r => r.SiteKey).HasMaxLength(100);
            b.HasIndex(r => new { r.CrawlId, r.UrlHash }).IsUnique();
            b.HasIndex(r => new { r.PageId, r.FetchedAt });
        });

        modelBuilder.Entity<DeadLetterJob>(b =>
        {
            b.Property(d => d.UrlHash).HasMaxLength(64);
            b.HasIndex(d => new { d.CrawlId, d.UrlHash }).IsUnique();
            b.HasIndex(d => d.Status);
        });

        modelBuilder.HasPostgresExtension("vector");

        modelBuilder.Entity<PageChunk>(b =>
        {
            b.Property(c => c.SiteKey).HasMaxLength(100);
            b.Property(c => c.ContentHash).HasMaxLength(64);
            b.Property(c => c.ChunkSetting).HasMaxLength(50);
            b.HasIndex(c => new { c.PageVersionId, c.ChunkSetting, c.ChunkIndex }).IsUnique();
            b.HasIndex(c => new { c.SiteKey, c.IsCurrent });
            b.HasIndex(c => c.PageId);
            b.HasIndex(c => c.ContentHash);
            b.HasOne<Page>().WithMany().HasForeignKey(c => c.PageId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<PageVersion>().WithMany().HasForeignKey(c => c.PageVersionId).OnDelete(DeleteBehavior.Cascade);

            // Keyword half of hybrid retrieval: the heading path weighs more than the body text.
            b.Property<NpgsqlTsVector>("SearchVector")
                .HasComputedColumnSql(
                    "setweight(to_tsvector('english', coalesce(heading_path, '')), 'A') || " +
                    "setweight(to_tsvector('english', coalesce(text, '')), 'B')",
                    stored: true);
            b.HasIndex("SearchVector").HasMethod("GIN");
        });

        modelBuilder.Entity<ChunkEmbedding>(b =>
        {
            b.HasKey(e => e.ChunkId);
            b.Property(e => e.Model).HasMaxLength(100);
            var comparer = new ValueComparer<float[]>((a, c) => a!.SequenceEqual(c!), v => v.Length, v => v.ToArray());
            b.Property(e => e.Vector)
                .HasColumnType($"vector({ChunkEmbedding.Dimensions})")
                .HasConversion(v => new Vector(v), v => v.ToArray(), comparer);
            b.HasIndex(e => e.Vector).HasMethod("hnsw").HasOperators("vector_cosine_ops");
            b.HasOne<PageChunk>().WithOne().HasForeignKey<ChunkEmbedding>(e => e.ChunkId).OnDelete(DeleteBehavior.Cascade);
        });

        // Knowledge graph (Track 1). Written with SQL by GraphRepository; mapped here so the schema is a migration.
        modelBuilder.Entity<KgNode>(b =>
        {
            b.ToTable("kg_node");
            b.Property(n => n.Type).HasMaxLength(30);
            b.Property(n => n.Key).HasMaxLength(500);
            b.Property(n => n.Name).HasMaxLength(500);
            b.HasIndex(n => new { n.Type, n.Key }).IsUnique();
            b.Property(n => n.Embedding)
                .HasColumnType($"vector({ChunkEmbedding.Dimensions})")
                .HasConversion(
                    v => v == null ? null : new Vector(v),
                    v => v == null ? null : v.ToArray(),
                    new ValueComparer<float[]?>((a, c) => a == null ? c == null : c != null && a.SequenceEqual(c), v => v == null ? 0 : v.Length, v => v == null ? null : v.ToArray()));
            b.HasIndex(n => n.Embedding).HasMethod("hnsw").HasOperators("vector_cosine_ops");
        });

        modelBuilder.Entity<KgAlias>(b =>
        {
            b.ToTable("kg_alias");
            b.Property(a => a.Alias).HasMaxLength(500);
            b.Property(a => a.Normalized).HasMaxLength(500);
            b.HasIndex(a => new { a.NodeId, a.Normalized }).IsUnique();
            b.HasIndex(a => a.Normalized);
            b.HasOne<KgNode>().WithMany().HasForeignKey(a => a.NodeId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KgEdge>(b =>
        {
            b.ToTable("kg_edge");
            b.Property(e => e.Type).HasMaxLength(30);
            b.Property(e => e.Properties).HasColumnType("jsonb");
            b.HasIndex(e => new { e.SourceId, e.TargetId, e.Type }).IsUnique();
            b.HasIndex(e => e.TargetId);
            b.HasOne<KgNode>().WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<KgNode>().WithMany().HasForeignKey(e => e.TargetId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KgEvidence>(b =>
        {
            b.ToTable("kg_evidence");
            b.Property(e => e.SourceUrl).HasMaxLength(2000);
            b.HasIndex(e => e.EdgeId);
            b.HasIndex(e => e.ChunkId);
            b.HasIndex(e => e.PageVersionId);
            b.HasOne<KgEdge>().WithMany().HasForeignKey(e => e.EdgeId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<PageChunk>().WithMany().HasForeignKey(e => e.ChunkId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KgMergeLog>(b =>
        {
            b.ToTable("kg_merge_log");
            b.Property(m => m.Rule).HasMaxLength(30);
            b.HasIndex(m => m.NodeId);
            b.HasOne<KgNode>().WithMany().HasForeignKey(m => m.NodeId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KgExtractionLog>(b =>
        {
            b.ToTable("kg_extraction_log");
            b.Property(l => l.Status).HasMaxLength(20);
            b.HasIndex(l => l.PageVersionId);
        });

        modelBuilder.Entity<AiCacheEntry>(b =>
        {
            b.HasKey(c => c.Key);
            b.Property(c => c.Key).HasMaxLength(64);
            b.Property(c => c.Model).HasMaxLength(100);
            b.Property(c => c.Payload).HasColumnType("jsonb");
        });

        modelBuilder.Entity<AiUsage>(b =>
        {
            b.Property(u => u.Model).HasMaxLength(100);
            b.Property(u => u.ContentHash).HasMaxLength(64);
            b.Property(u => u.CostUsd).HasPrecision(18, 8);
            b.HasIndex(u => u.At);
            b.HasIndex(u => new { u.Purpose, u.At });
        });

        modelBuilder.Entity<AiDeadLetter>(b =>
        {
            b.Property(d => d.JobKey).HasMaxLength(100);
            b.Property(d => d.Payload).HasColumnType("jsonb");
            b.HasIndex(d => d.JobKey).IsUnique();
            b.HasIndex(d => d.Status);
        });

        foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(e => typeof(Entity).IsAssignableFrom(e.ClrType)))
        {
            modelBuilder.Entity(entity.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
        }

        ApplySnakeCaseNames(modelBuilder);
    }

    private static void ApplySnakeCaseNames(ModelBuilder modelBuilder)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            entity.SetTableName(ToSnake(entity.ClrType.Name switch
            {
                nameof(Page) => "Pages",
                nameof(PageVersion) => "PageVersions",
                nameof(PageLink) => "PageLinks",
                nameof(AiCacheEntry) => "AiCache",
                nameof(AiUsage) => "AiUsage",
                nameof(AiDeadLetter) => "AiDeadLetters",
                nameof(KgNode) => "KgNode",
                nameof(KgAlias) => "KgAlias",
                nameof(KgEdge) => "KgEdge",
                nameof(KgEvidence) => "KgEvidence",
                nameof(KgMergeLog) => "KgMergeLog",
                nameof(KgExtractionLog) => "KgExtractionLog",
                var n when n.EndsWith('s') => n,
                var n => n + "s"
            }));

            var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            foreach (var property in entity.GetProperties())
            {
                if (property.Name == "xmin")
                {
                    continue;
                }

                property.SetColumnName(ToSnake(property.GetColumnName(table) ?? property.Name));
            }

            foreach (var key in entity.GetKeys())
            {
                key.SetName(ToSnake(key.GetName() ?? string.Empty));
            }

            foreach (var index in entity.GetIndexes())
            {
                index.SetDatabaseName(ToSnake(index.GetDatabaseName() ?? string.Empty));
            }

            foreach (var fk in entity.GetForeignKeys())
            {
                fk.SetConstraintName(ToSnake(fk.GetConstraintName() ?? string.Empty));
            }
        }
    }

    private static string ToSnake(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length + 6);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && name[i - 1] != '_' && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
