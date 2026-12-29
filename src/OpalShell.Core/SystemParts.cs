namespace OpalShell.Core;

/// <summary>What the system information in the menu bar shows.</summary>
[Flags]
public enum SystemParts { None = 0, Processor = 1, Memory = 2, Drive = 4, Network = 8, Usual = Processor | Memory | Drive }
