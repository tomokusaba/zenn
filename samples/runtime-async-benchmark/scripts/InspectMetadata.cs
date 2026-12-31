using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

foreach (var argument in args)
{
    InspectAssembly(argument);
}

static void InspectAssembly(string path)
{
    using var stream = File.OpenRead(path);
    using var peReader = new PEReader(stream);
    var metadataReader = peReader.GetMetadataReader();
    var stateMachineTypes = 0;
    var runtimeAsyncMethods = 0;

    foreach (var typeHandle in metadataReader.TypeDefinitions)
    {
        var type = metadataReader.GetTypeDefinition(typeHandle);
        if (metadataReader.GetString(type.Name).Contains("d__", StringComparison.Ordinal))
        {
            stateMachineTypes++;
        }
    }

    foreach (var methodHandle in metadataReader.MethodDefinitions)
    {
        var method = metadataReader.GetMethodDefinition(methodHandle);
        if (((int)method.ImplAttributes & 0x2000) != 0)
        {
            runtimeAsyncMethods++;
        }
    }

    Console.WriteLine($"[{Path.GetFullPath(path)}]");
    Console.WriteLine($"StateMachineTypes={stateMachineTypes}");
    Console.WriteLine($"RuntimeAsyncMethods={runtimeAsyncMethods}");
}
