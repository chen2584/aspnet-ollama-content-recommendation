using Microsoft.Extensions.AI;
using MongoDB.Driver;
using Recommendations.Api.Articles;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddHttpClient<BlogService>();

builder.AddOllamaApiClient("voyage-4-nano")
    .AddEmbeddingGenerator(); // IEmbeddingGenerator

builder.Services.AddSingleton<IMongoClient>(new MongoClient("mongodb://localhost:27017?directConnection=true"));

// Add services to the container.

var app = builder.Build();

app.MapPost("embeddings/generate", async(BlogService blogService,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IMongoClient mongoClient,
    ILogger<Program> logger) =>
{
    var database = mongoClient.GetDatabase("recommendations");
    var collection = database.GetCollection<Article>("articles");

    var articles = new List<Article>();

    foreach (var articleUrl in File.ReadAllLines("sitemap_urls.txt"))
    {
        try
        {
            var (title, content) = await blogService.GetTitleAndContentAsync(articleUrl);

            var embedding = await embeddingGenerator.GenerateAsync(content);

            var article = new Article
            {
                Url = articleUrl,
                Title = title,
                Content = content,
                Embedding = embedding.Vector.ToArray()
            };

            articles.Add(article);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error processing article URL: {Url}", articleUrl);
        }
    }

    await collection.InsertManyAsync(articles);
    return Results.Ok();
});

app.MapGet("article/{slug}/recommendations", async(string slug,
    BlogService blogService,
    IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator,
    IMongoClient mongoClient) =>
{
    var articleUrl = File.ReadAllLines("sitemap_urls.txt").FirstOrDefault(url => url.EndsWith(slug));
    
    if (string.IsNullOrEmpty(articleUrl))
    {
        return Results.NotFound("Article not found");
    }

    var (title, content) = await blogService.GetTitleAndContentAsync(articleUrl);

    var embedding = await embeddingGenerator.GenerateAsync(content);
    
    var vectorSearchOptions = new VectorSearchOptions<Article>
    {
        IndexName = "vector_index",
        Filter = Builders<Article>.Filter.Where(a => a.Title != title), // Can be URL or Id if exist
        Exact = true
        // NumberOfCandidates = 10
    };

    var database = mongoClient.GetDatabase("recommendations");
    var collection = database.GetCollection<Article>("articles");

    var result = await collection.Aggregate()
        .VectorSearch(x => x.Embedding, embedding.Vector.ToArray(), 3, vectorSearchOptions)
        .ToListAsync();
        
    return Results.Ok(new
    {
        Article = new { Title = title, Url = articleUrl },
        Recommendations = result.Select(r => new { r.Title, r.Url })
    });
});

app.MapDefaultEndpoints();

// Configure the HTTP request pipeline.

app.UseHttpsRedirection();

app.Run();
