using System.Runtime.InteropServices;

// Everything OpalShell calls is part of Windows. Without this, a file of the same name beside the program would be used first.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
