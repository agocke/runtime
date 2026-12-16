# MSBuild repository local tasks
This directory contains shipping MSBuild tasks and non-shipping tasks which don't contribute to restore inputs. Custom reusable tasks used during the build live in https://github.com/dotnet/arcade.

## Task sandbox (experimental)

`DeclaredExec` runs an external program with the file access declared in the target. The sandbox applies to the program, not to the MSBuild tasks that prepare its arguments and inputs.

### Usage

Build on Linux with `/p:EnableExperimentalTaskSandbox=true` to opt in. This requires Landlock ABI 3 or later.

The first use is `ILLinkTrimAssembly` in [eng/illink.targets](../../eng/illink.targets). With the flag enabled, it passes references explicitly instead of searching directories. Other targets and the default build still use the shipping `ILLink` task.

Run the sandbox tests with:

```sh
./dotnet.sh test src/tasks/TaskSandbox.Tests
```

### Running a tool

If the target already knows the arguments and inputs, call `DeclaredExec` directly:

```xml
<DeclaredExec Executable="$(GeneratorPath)"
              Arguments="@(GeneratorArgument)"
              DeclaredInputs="@(Schema)"
              OutputDirectory="$(GeneratedDirectory)" />
```

Pass one item per argument. Unlike `Exec Command="..."`, `DeclaredExec` doesn't invoke a shell. Don't add quotes around arguments that contain spaces.

Declare the files the program needs to read. Every declared input must exist when the tool runs. **The tool owns its output directory.** `DeclaredExec` deletes its contents before each run, so never point it at a shared directory. Omit `OutputDirectory` if the tool produces no files.

### Planning a complex invocation

When the command line is easier to build in C#, use an ordinary MSBuild task to return properties and items through `[Output]` parameters. The task doesn't need to reference the sandbox assembly.

For example, [PlanILLink](SandboxedTasks/PlanILLink.cs) computes the linker response file contents and the list of files the linker needs. The target writes the response file outside the linker's output directory, passes `@path` as an argument, and declares the file as an input:

```xml
<PlanILLink AssemblyPaths="@(_ILLinkAssemblyToTrim)"
            ReferenceAssemblyPaths="@(_ILLinkReferenceAssembly)"
            RootAssemblyNames="@(ILLinkTrimInputAssembly)"
            RemoveSymbols="$(_ILLinkRemoveSymbols)"
            OutputDirectory="$(ILLinkTrimOutputPath)">
  <Output TaskParameter="Inputs" ItemName="_ILLinkInputs" />
  <Output TaskParameter="ResponseFileCommands" PropertyName="_ILLinkResponse" />
</PlanILLink>

<PropertyGroup>
  <_ILLinkResponseFile>$(IntermediateOutputPath)ILLink.rsp</_ILLinkResponseFile>
</PropertyGroup>

<WriteLinesToFile File="$(_ILLinkResponseFile)"
                  Lines="$(_ILLinkResponse)"
                  Encoding="UTF-8"
                  Overwrite="true" />

<ItemGroup>
  <FileWrites Include="$(_ILLinkResponseFile)" />
  <_ILLinkArgument Include="$(_ILLinkToolDirectory)illink.dll" />
  <_ILLinkArgument Include="@$(_ILLinkResponseFile)" />
</ItemGroup>

<DeclaredExec Executable="$(_ILLinkHost)"
              Arguments="@(_ILLinkArgument)"
              DeclaredImages="$(_ILLinkToolDirectory)"
              DeclaredInputs="@(_ILLinkInputs);$(_ILLinkResponseFile)"
              OutputDirectory="$(ILLinkTrimOutputPath)" />
```

ILLink interprets `@path`. `DeclaredExec` passes it literally, just like any other argument. Passing a path doesn't grant access to the file.

`DeclaredImages` lists extra directories the program loads code from. Here the executable is `dotnet`, so the linker directory is separate.

### Sandbox guarantees

`DeclaredExec` starts a launcher that applies Landlock and replaces itself with the tool using `execve`. MSBuild's `ToolTask` still handles logging, timeouts, exit codes, and cancellation.

- **Reads:** The tool can read its inputs, executable directory, and declared image directories. It can list each input's directory to find companion files. System paths such as `/etc`, `/proc`, `/sys`, `/usr`, and library directories remain readable.
- **Writes:** The tool can write files in its output directory and a private `TMPDIR` that is deleted afterward. After a successful exit, `DeclaredExec` checks the output directory for symbolic links and reports any as `TSB0002` errors.
- **Environment:** The launcher passes through `PATH`, `HOME`, locale and time zone settings, and `DOTNET_*` variables except `DOTNET_CLI_*`.

### Limitations

- **Swallowed access errors:** A denied read or write fails the tool unless the tool catches the error and continues without the file. Always compare outputs against an ordinary build.
- **Metadata probes:** Filesystem metadata probes such as `File.Exists` are not confined.
- **Build dependencies:** The sandbox doesn't track files read while preparing the invocation. If another target produces such a file, make that dependency explicit in MSBuild.
- **Caching:** The sandbox does not cache results.
