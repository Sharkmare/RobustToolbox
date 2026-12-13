using System.Collections.Concurrent;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using ILVerify;
using NUnit.Framework;

namespace Robust.Shared.Tests.ContentPack
{
    [TestFixture]
    internal sealed class AssemblyTypeCheckerVerifyTest
    {
        internal struct UnmanagedHolder<T> where T : unmanaged
        {
            public T Value;
        }

        internal static class UnmanagedConstraintUser
        {
            public static int ReadHeld(int value)
            {
                var holder = new UnmanagedHolder<int> { Value = value };
                return holder.Value;
            }
        }

        private sealed class DirectoryResolver : IResolver
        {
            private readonly string[] _directories =
            {
                Path.GetDirectoryName(typeof(int).Assembly.Location)!,
                AppContext.BaseDirectory
            };

            private readonly ConcurrentDictionary<string, PEReader?> _readers = new();

            public PEReader? ResolveAssembly(AssemblyNameInfo assemblyName)
            {
                return _readers.GetOrAdd(assemblyName.Name!, name =>
                {
                    foreach (var directory in _directories)
                    {
                        var path = Path.Combine(directory, $"{name}.dll");
                        if (File.Exists(path))
                            return new PEReader(File.OpenRead(path));
                    }

                    return null;
                });
            }

            public PEReader? ResolveModule(AssemblyNameInfo referencingAssembly, string fileName)
            {
                throw new NotSupportedException();
            }
        }

        [Test]
        public void TestUnmanagedConstraintVerifies()
        {
            var assemblyPath = typeof(AssemblyTypeCheckerVerifyTest).Assembly.Location;
            using var peReader = new PEReader(File.OpenRead(assemblyPath));
            var reader = peReader.GetMetadataReader();

            var verifier = new Verifier(new DirectoryResolver());
            verifier.SetSystemModuleName(new AssemblyNameInfo("System.Runtime"));

            var userType = reader.TypeDefinitions.Single(handle =>
                reader.GetString(reader.GetTypeDefinition(handle).Name) == nameof(UnmanagedConstraintUser));

            var messages = verifier.Verify(peReader, userType, verifyMethods: true)
                .Select(result => result.Args == null ? result.Message : string.Format(result.Message, result.Args))
                .ToList();

            Assert.That(messages, Is.Empty);
        }
    }
}
