// Confirms that every outside type and member used by a program exists in the real .NET Framework 4.6.
// Usage: ApiCheck.exe <program> <folder of reference assemblies>
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

public static class ApiCheck
{
    public static int Main(string[] a)
    {
        var resolver = new Folder(a[1]);
        ModuleDefinition m = ModuleDefinition.ReadModule(a[0], new ReaderParameters { AssemblyResolver = resolver });
        int bad = 0, count = 0;
        foreach (MemberReference r in m.GetMemberReferences().Concat(m.GetTypeReferences().Cast<MemberReference>()))
        {
            count++;
            object found = null;
            try
            {
                if (r is MethodReference) found = ((MethodReference)r).DeclaringType.IsArray ? r : (object)((MethodReference)r).Resolve();
                else if (r is FieldReference) found = ((FieldReference)r).Resolve();
                else found = ((TypeReference)r).Resolve();
            }
            catch (AssemblyResolutionException) { }
            if (found != null) continue;
            bad++;
            Console.WriteLine("MISSING " + r.FullName);
        }
        Console.WriteLine(count + " outside members checked, " + bad + " missing");
        return bad;
    }

    private sealed class Folder : BaseAssemblyResolver
    {
        private readonly string folder;
        private readonly Dictionary<string, AssemblyDefinition> seen = new Dictionary<string, AssemblyDefinition>();
        public Folder(string f) { folder = f; }
        public override AssemblyDefinition Resolve(AssemblyNameReference name)
        {
            AssemblyDefinition d;
            if (seen.TryGetValue(name.Name, out d)) return d;
            string p = Path.Combine(folder, name.Name + ".dll");
            if (!File.Exists(p)) throw new AssemblyResolutionException(name);
            return seen[name.Name] = AssemblyDefinition.ReadAssembly(p, new ReaderParameters { AssemblyResolver = this });
        }
        public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters p) { return Resolve(name); }
    }
}
