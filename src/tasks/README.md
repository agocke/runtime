# MSBuild repository local tasks
This directory contains shipping MSBuild tasks and non-shipping tasks which don't contribute to restore inputs. Custom reusable tasks used during the build live in https://github.com/dotnet/arcade.

## Task I/O contracts and the task sandbox (experimental)

A task can declare its file I/O contract with `[MSBuildDeclaredIOTask]` (`Common/TaskSandbox`):

- `Pure = true`: the task reads and writes no files.
- `SandboxVersion = 1`: callers list every file the task, or a tool it runs, reads or writes in its `ITaskItem[] DeclaredInputs` and `DeclaredOutputs` parameters. The task opens those files through `TaskPaths.GetInputPath`/`GetOutputPath`, and maps a directory that its tool writes declared outputs into (such as ILLink's `-out`) through `TaskPaths.GetExecutionDirectory`. All three return paths unchanged outside the sandbox.

The contracts exist only in builds with `EnableExperimentalTaskSandbox=true`, so official builds and shipped task assemblies don't change. That property defines `TASK_SANDBOX` for the task assembly, which compiles in the attribute, the `Declared*` parameters (both under `#if TASK_SANDBOX`) and the sandbox's `TaskPaths` mapping; other builds compile `TaskPaths` as an identity mapping. MSBuild rejects a parameter the task doesn't have, so each call site has an ordinary invocation and one that passes the declarations, conditioned on the property.

Building with `--mt false /p:EnableExperimentalTaskSandbox=true` (Linux with Landlock) validates these contracts. MSBuild's multithreaded mode, which is on by default, rejects custom task factories, so sandbox builds turn it off. The tasks registered in `eng/TaskSandbox.targets` then run through `TaskSandbox/TaskSandboxFactory`, which runs each invocation in its own host process under Landlock. Child processes, such as a `ToolTask`'s tool, inherit the same restrictions:

- The task may read only its declared inputs, its execution image (runtime, MSBuild and task assemblies) and system files (`/etc`, `/proc`, `/sys`, `/usr` and the library directories), so machine state such as CPU topology, cgroup limits and time zones is visible, as in Bazel's sandbox. Declared inputs are also readable at their own paths, but pass a tool mapped paths: tools often probe next to their inputs (ILLink lists an assembly's directory for satellite assemblies), and only the execution root's directories list just the declared files.
- Its writes go to a private staging root, which is why output paths must be mapped. After the task succeeds, the staging root must contain exactly the declared outputs, which are then published.

Undeclared reads, undeclared writes and missing outputs fail the build, unless the task catches the access error and continues without the file, so compare outputs with an ordinary build. Outside CI (`DeterministicSourcePaths`), trimmed assemblies differ in their debug directory, because only the sandbox always preserves the compiler's PDB path. Undeclared files that a tool merely probes for are absent from the execution root, so such a probe silently takes the tool's fallback; like Bazel, the sandbox does not report these, so declare the optional files a tool reads when they exist (ILLink's sandboxed call declares the symbols beside its references). Metadata probes such as `File.Exists` are not confined. A tool's logged command line, and diagnostics that name mapped files, show staging paths. ILLink's experimental invocation cache (`ILLINK_EXPERIMENTAL_CACHE`) is not supported in sandbox builds.

To adopt the contract for another task: mark the task and add its `Declared*` parameters under `#if TASK_SANDBOX`, map its file opens through `TaskPaths`, add the sandbox invocation that declares its inputs and outputs at each call site, and add it to `eng/TaskSandbox.targets`. Run the sandbox tests with `./dotnet.sh test src/tasks/TaskSandbox.Tests`.
