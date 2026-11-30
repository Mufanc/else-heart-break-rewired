open System.IO
open Mono.Cecil

for file in Directory.EnumerateFiles(fsi.CommandLineArgs[1], "*.dll") |> Seq.sort do
    use assembly = AssemblyDefinition.ReadAssembly(file)

    for ty in assembly.MainModule.Types do
        if ty.IsClass && ty.Name <> "<Module>" then
            printfn "%s\t%s\t%s" assembly.Name.Name ty.Namespace ty.Name
