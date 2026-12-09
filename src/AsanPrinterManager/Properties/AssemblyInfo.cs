using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("Asan Printer Manager")]
[assembly: AssemblyDescription("Windows 10/11 Native Printer Backup and Migration Utility (.NET Framework 4.8)")]
#if DEBUG
[assembly: AssemblyConfiguration("Debug")]
#else
[assembly: AssemblyConfiguration("Release")]
#endif
[assembly: AssemblyCompany("Enterprise Desktop Operations")]
[assembly: AssemblyProduct("Asan Printer Manager")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Enterprise Desktop Operations. All rights reserved.")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

[assembly: ComVisible(false)]
[assembly: Guid("7b4d3e92-84c5-4918-b1a3-9c12e4f05d21")]

[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]
[assembly: AssemblyInformationalVersion("2.0.0")]
#if FRAMEWORK_CSC
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
#endif
