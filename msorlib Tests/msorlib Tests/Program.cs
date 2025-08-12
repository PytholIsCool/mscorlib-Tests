using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;

namespace msorlib_Tests {
    static class T {
        static int pass, fail;
        public static void Run(string name, Action test) {
            try { test(); Console.WriteLine($"[PASS] {name}"); pass++; } catch (Exception ex) { Console.WriteLine($"[FAIL] {name}: {ex.GetType().Name}: {ex.Message}"); fail++; }
        }
        public static void True(bool cond, string msg = "expected true") { if (!cond) throw new Exception(msg); }
        public static void NotNull(object o, string msg = "expected non-null") { if (o is null) throw new Exception(msg); }
        public static void Eq<Tv>(Tv a, Tv b, string msg = null) { if (!Equals(a, b)) throw new Exception(msg ?? $"expected {a} == {b}"); }
        public static void Summary() => Console.WriteLine($"\nDone. Passed={pass}, Failed={fail}");
    }

    public class SampleBase { public int BaseField; }
    public class Sample<T> : SampleBase {
        public T Value;
        public T Prop { get; set; }
        public List<T> MakeList(T item) => new List<T> { item };
        public void Overload() { }
        public void Overload(int x) { }
        public class Nested { }
        public Sample() { }
        public Sample(T v) { Value = v; }
        public static T StaticEcho(T v) => v;
    }

    internal class Program {
        static MethodInfo FindMethod(Type t, string name, bool isStatic, int paramCount) {
            var flags = BindingFlags.Public | BindingFlags.NonPublic |
                        (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            var m = t.GetMethods(flags).FirstOrDefault(mi =>
                mi.Name == name && mi.GetParameters().Length == paramCount && mi.IsStatic == isStatic) ?? throw new MissingMethodException(t.FullName, name);
            return m;
        }

        static PropertyInfo FindProp(Type t, string name, bool isStatic) {
            var flags = BindingFlags.Public | BindingFlags.NonPublic |
                        (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            var p = t.GetProperty(name, flags);
            return p ?? throw new MissingMemberException(t.FullName, name);
        }

        static void Main(string[] args) {
            // AppDomain/Assembly/Type enumeration
            T.Run("AppDomain.get_CurrentDomain exists + invokes", () => {
                var t = typeof(AppDomain);
                var getter = FindMethod(t, "get_CurrentDomain", isStatic: true, paramCount: 0);
                var dom = (AppDomain)getter.Invoke(null, null);
                T.NotNull(dom);
            });

            T.Run("AppDomain.GetAssemblies exists + returns", () => {
                var t = typeof(AppDomain);
                var m = FindMethod(t, "GetAssemblies", isStatic: false, paramCount: 0);
                var dom = AppDomain.CurrentDomain;
                var asms = (Assembly[])m.Invoke(dom, null);
                T.True(asms.Length > 0, "no assemblies returned");
            });

            T.Run("Assembly.GetTypes exists + returns", () => {
                var tAsm = typeof(Assembly);
                var m = FindMethod(tAsm, "GetTypes", isStatic: false, paramCount: 0);
                var types = (Type[])m.Invoke(typeof(object).Assembly, null);
                T.True(types.Length > 0, "no types in mscorlib/System.Private.CoreLib");
            });

            // RuntimeType getters that ill resolve in C++
            T.Run("RuntimeType.get_* getters exist on a runtime Type", () => {
                // a concrete Type instance to act on
                var typeInstance = typeof(List<int>);     // target for invocation
                var runtimeType = typeInstance.GetType(); // this is System.RuntimeType

                MethodInfo Get(string name) =>
                    runtimeType.GetMethod(name,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? throw new MissingMethodException(runtimeType.FullName, name);

                T.NotNull(Get("get_Name"));
                T.NotNull(Get("get_Namespace"));
                T.NotNull(Get("get_FullName"));
                T.NotNull(Get("get_IsGenericType"));
                T.NotNull(Get("get_IsGenericTypeDefinition"));
                T.NotNull(Get("get_IsArray"));
                T.NotNull(Get("get_IsPointer"));
                T.NotNull(Get("get_IsByRef"));

                // and the methods (not getters)
                T.NotNull(runtimeType.GetMethod("GetGenericTypeDefinition", BindingFlags.Instance | BindingFlags.Public));
                T.NotNull(runtimeType.GetMethod("GetGenericArguments", BindingFlags.Instance | BindingFlags.Public));
                T.NotNull(runtimeType.GetMethod("GetElementType", BindingFlags.Instance | BindingFlags.Public));
            });

            // Generic type behaviors
            T.Run("GenericTypeDefinition roundtrip", () => {
                var def = typeof(List<>);
                var closed = typeof(List<int>);
                T.True(def.IsGenericTypeDefinition);
                T.True(closed.IsGenericType);
                T.True(!closed.IsGenericTypeDefinition);
                T.Eq(closed.GetGenericTypeDefinition(), def);
                var args = closed.GetGenericArguments();
                T.Eq(args.Length, 1);
                T.Eq(args[0], typeof(int));
            });

            // Array/Pointer/ByRef flags
            T.Run("Array / Pointer / ByRef flags + element type", () => {
                var arr = typeof(int[]);
                T.True(arr.IsArray);
                T.Eq(arr.GetElementType(), typeof(int));

                var ptr = typeof(int).MakePointerType();      // no unsafe code; metadata only
                T.True(ptr.IsPointer);
                T.Eq(ptr.GetElementType(), typeof(int));

                var byref = typeof(int).MakeByRefType();
                T.True(byref.IsByRef);
                T.Eq(byref.GetElementType(), typeof(int));

                T.True(typeof(int).GetElementType() == null, "non-element type should have null element");
            });

            // Name/Namespace/FullName
            T.Run("Name/Namespace/FullName getters", () => {
                var t = typeof(Dictionary<string, int>);
                T.Eq(t.Name.Contains("Dictionary"), true);
                T.Eq(t.Namespace, "System.Collections.Generic");
                T.True(!string.IsNullOrEmpty(t.FullName));
            });

            // Methods + parameters + return type
            T.Run("GetMethods + MethodBase.GetParameters + ReturnType", () => {
                var t = typeof(Sample<int>);
                var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                T.True(methods.Length > 0);

                var makeList = methods.First(m => m.Name == nameof(Sample<int>.MakeList));
                T.Eq(makeList.ReturnType, typeof(List<int>));
                var ps = makeList.GetParameters();
                T.Eq(ps.Length, 1);
                T.Eq(ps[0].ParameterType, typeof(int));

                var overloads = methods.Where(m => m.Name == "Overload").ToArray();
                T.Eq(overloads.Length, 2);
                T.True(overloads.Any(m => m.GetParameters().Length == 0));
                T.True(overloads.Any(m => m.GetParameters().Length == 1));
            });

            // Fields
            T.Run("GetFields + FieldInfo.FieldType + static/instance", () => {
                var t = typeof(Sample<int>);
                var fields = t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                T.True(fields.Any(f => f.Name == nameof(Sample<int>.Value) && f.FieldType == typeof(int)));
                // inherited field
                var inherited = t.GetField(nameof(SampleBase.BaseField), BindingFlags.Public | BindingFlags.Instance);
                T.NotNull(inherited);
                T.Eq(inherited.FieldType, typeof(int));
            });

            // Properties
            T.Run("GetProperties + PropertyInfo.PropertyType + accessors", () => {
                var t = typeof(Sample<int>);
                var props = t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                var p = props.First(pp => pp.Name == nameof(Sample<int>.Prop));
                T.Eq(p.PropertyType, typeof(int));
                T.True(p.GetMethod != null && p.SetMethod != null);
            });

            // Constructors
            T.Run("GetConstructors + parameters", () => {
                var t = typeof(Sample<int>);
                var ctors = t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                T.True(ctors.Length >= 2);
                T.True(ctors.Any(c => c.GetParameters().Length == 0));
                T.True(ctors.Any(c => c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType == typeof(int)));
            });

            // Interfaces/Nested/Enums
            T.Run("Interfaces, NestedTypes, Enums", () => {
                var t = typeof(Dictionary<string, int>);
                var ifaces = t.GetInterfaces();
                T.True(ifaces.Length > 0);

                var nt = typeof(Sample<int>).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
                T.True(nt.Any(n => n.Name == "Nested"));

                var e = typeof(ConsoleColor);
                T.True(e.IsEnum);
                T.Eq(Enum.GetUnderlyingType(e), typeof(int));
            });

            // Calling the names ill sig on RuntimeType
            T.Run("Invoke RuntimeType getters by name", () => {
                var typ = typeof(List<int>);                           // runtime type instance
                var rt = typ.GetType();                                // System.RuntimeType
                object target = typ;

                object Call(string getter) {
                    var m = FindMethod(rt, getter, isStatic: false, paramCount: 0);
                    return m.Invoke(target, null);
                }

                T.True((bool)Call("get_IsGenericType"));
                T.True(!(bool)Call("get_IsArray"));
                T.Eq(((Type)FindMethod(rt, "GetGenericTypeDefinition", false, 0).Invoke(target, null)), typeof(List<>));
                var ga = (Type[])FindMethod(rt, "GetGenericArguments", false, 0).Invoke(target, null);
                T.Eq(ga.Length, 1);
                T.Eq(ga[0], typeof(int));
                T.NotNull(FindMethod(rt, "GetElementType", false, 0));
            });

            // Property access via PropertyInfo (alternate path)
            T.Run("PropertyInfo: CurrentDomain property", () => {
                var p = FindProp(typeof(AppDomain), "CurrentDomain", isStatic: true);
                var dom = (AppDomain)p.GetValue(null);
                T.NotNull(dom);
            });

            T.Summary();
        }
    }
}