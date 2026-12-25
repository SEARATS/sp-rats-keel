using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SeaPowerKeel.Audio.Game;

/// <summary>The game's types and objects, found by name: the one place Keel Audio touches the game without a hook.</summary>
internal static class GameTypes
{
    private static readonly Dictionary<string, Type> found = new();
    private static readonly Dictionary<(Type, string), Func<object, object>> readers = new();
    private static readonly Dictionary<Type, (MethodInfo exists, PropertyInfo instance)> singletons = new();

    /// <summary>Every member, public or not, static or not.</summary>
    internal const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    /// <summary>A type by its full name (nested types with '+') in any loaded assembly, or null.</summary>
    public static Type Get(string name)
    {
        if (found.TryGetValue(name, out Type t))
            return t;
        t = Type.GetType(name, false);
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (t != null)
                break;
            try
            {
                t = a.GetType(name, false);
            }
            catch (Exception)
            {
                // an assembly whose types do not load (a broken mod): the type is not in it
            }
        }
        found[name] = t;
        return t;
    }

    // Private members of base types are not returned for a subclass: each level is asked in turn.
    public static FieldInfo Field(Type t, string name) => Walk(t, x => x.GetField(name, Any | BindingFlags.DeclaredOnly));

    public static PropertyInfo Property(Type t, string name) => Walk(t, x => x.GetProperty(name, Any | BindingFlags.DeclaredOnly));

    public static MethodInfo Method(Type t, string name, Type[] args) =>
        Walk(t, x => x.GetMethod(name, Any | BindingFlags.DeclaredOnly, null, args, null));

    private static T Walk<T>(Type t, Func<Type, T> find) where T : class
    {
        for (; t != null; t = t.BaseType)
            if (find(t) is T hit)
                return hit;
        return null;
    }

    /// <summary>A field or property of a game object by name, or null when this build has none or the object is null.</summary>
    public static object Member(object obj, string name)
    {
        if (obj == null)
            return null;
        (Type, string) key = (obj.GetType(), name);
        if (!readers.TryGetValue(key, out Func<object, object> read))
            readers[key] = read = Reader(key.Item1, name);
        return read(obj);
    }

    public static AudioSource Source(object obj, string name) => Member(obj, name) as AudioSource;

    /// <summary>True when the type (or a base type) has a field, property or method of this name.</summary>
    public static bool Has(string type, string member)
    {
        Type t = Get(type);
        return t != null && (Field(t, member) != null || Property(t, member) != null || Walk(t, x => x.GetMember(member, Any | BindingFlags.DeclaredOnly).FirstOrDefault()) != null);
    }

    private static readonly Dictionary<(string, string), Func<object>> statics = new();
    private static readonly Dictionary<(Type, string), MethodInfo> calls = new();

    /// <summary>A static field or property, or the result of a static method without arguments, of a game type; null when none.</summary>
    public static object Static(string type, string name)
    {
        if (!statics.TryGetValue((type, name), out Func<object> read))
            statics[(type, name)] = read = StaticReader(Get(type), name);
        return read();
    }

    private static Func<object> StaticReader(Type t, string name)
    {
        if (t == null)
            return () => null;
        FieldInfo f = Field(t, name);
        if (f != null && f.IsStatic)
            return () => f.GetValue(null);
        MethodInfo getter = Property(t, name)?.GetGetMethod(true) ?? Method(t, name, Type.EmptyTypes);
        return getter != null && getter.IsStatic ? () => getter.Invoke(null, null) : () => null;
    }

    /// <summary>A method without arguments called on a game object, or null.</summary>
    public static object Call(object obj, string method)
    {
        if (obj == null)
            return null;
        (Type, string) key = (obj.GetType(), method);
        if (!calls.TryGetValue(key, out MethodInfo m))
            calls[key] = m = Method(key.Item1, method, Type.EmptyTypes);
        return m?.Invoke(obj, null);
    }

    /// <summary>
    /// The game's single object of a manager type (SeaPower.Singleton), or null while there is none. The game's own
    /// Singleton.Instance makes one when there is none, so its InstanceExists is asked first.
    /// </summary>
    public static object Single(string typeName)
    {
        Type t = Get(typeName);
        if (t == null)
            return null;
        if (!singletons.TryGetValue(t, out var s))
        {
            Type generic = Get("SeaPower.Singleton`1")?.MakeGenericType(t);
            singletons[t] = s = generic == null ? (null, null) : (generic.GetMethod("InstanceExists", Any), generic.GetProperty("Instance", Any));
        }
        if (s.exists == null || s.instance == null || !(bool)s.exists.Invoke(null, new object[] { false }))
            return null;
        return s.instance.GetValue(null);
    }

    /// <summary>The live objects of a game type (once, when a hook is placed in a running mission).</summary>
    public static IEnumerable<UnityEngine.Object> Live(string typeName)
    {
        Type t = Get(typeName);
#pragma warning disable CS0618 // FindObjectsOfType: the call this Unity version has without sorting arguments
        return t == null ? Enumerable.Empty<UnityEngine.Object>() : UnityEngine.Object.FindObjectsOfType(t);
#pragma warning restore CS0618
    }

    /// <summary>The items of a game list or collection field, or none.</summary>
    public static IEnumerable<object> Items(object obj, string name) => (Member(obj, name) as IEnumerable)?.Cast<object>() ?? Enumerable.Empty<object>();

    /// <summary>The unit a game object belongs to: the nearest SeaPower.ObjectBase at or above it, or null.</summary>
    public static Component UnitOf(Component c)
    {
        Type unit = Get("SeaPower.ObjectBase");
        return c == null || unit == null ? null : c.GetComponentInParent(unit);
    }

    private static Func<object, object> Reader(Type type, string name)
    {
        FieldInfo f = Field(type, name);
        if (f != null)
            return f.GetValue;
        PropertyInfo p = Property(type, name);
        return p != null ? p.GetValue : _ => null;
    }
}
