var builder = DistributedApplication.CreateBuilder(args);

var ollama = builder.AddOllama("ollama")
    .WithDataVolume()
    .WithGPUSupport();

var voyage4 = ollama.AddHuggingFaceModel("voyage-4-nano", "jsonMartin/voyage-4-nano-gguf");


builder.AddProject<Projects.Recommendations_Api>("recommendations-api")
    .WithReference(voyage4)
    .WaitFor(voyage4);

builder.Build().Run();
