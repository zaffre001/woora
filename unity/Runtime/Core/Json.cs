// Small JSON reader (comments and trailing commas allowed) plus a checked view of the tree.
// The checked view remembers which keys were read, so misspelled keys become errors instead of being ignored.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Woora
{
    public sealed class Issue
    {
        public string Level, Path, Message, Hint;
        public override string ToString() => $"{Level} {Path}: {Message}" + (Hint == null ? "" : $" ({Hint})");
    }

    public sealed class JObj
    {
        public readonly List<string> Keys = new List<string>();
        public readonly Dictionary<string, object> Map = new Dictionary<string, object>();
        public readonly HashSet<string> Used = new HashSet<string>();
        public string Duplicate;
    }

    public static class Json
    {
        sealed class P
        {
            public string s; public int i;
            Exception Err(string m)
            {
                int line = 1, col = 1;
                for (int k = 0; k < i && k < s.Length; k++) if (s[k] == '\n') { line++; col = 1; } else col++;
                return new FormatException($"line {line}, column {col}: {m}");
            }
            void Ws()
            {
                while (i < s.Length)
                {
                    char c = s[i];
                    if (c == ' ' || c == '\n' || c == '\r' || c == '\t' || c == '﻿') i++;
                    else if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; }
                    else if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                    {
                        int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                        if (e < 0) throw Err("comment is not closed");
                        i = e + 2;
                    }
                    else break;
                }
            }
            public object Doc() { var v = Val(0); Ws(); if (i < s.Length) throw Err("unexpected text after the document"); return v; }
            object Val(int depth)
            {
                if (depth > 64) throw Err("nested too deeply");
                Ws();
                if (i >= s.Length) throw Err("unexpected end of file");
                char c = s[i];
                if (c == '{')
                {
                    i++; var o = new JObj();
                    while (true)
                    {
                        Ws(); if (i < s.Length && s[i] == '}') { i++; return o; }
                        if (i >= s.Length || s[i] != '"') throw Err("expected a key in quotes or }");
                        string k = Str(); Ws();
                        if (i >= s.Length || s[i] != ':') throw Err($"expected : after \"{k}\"");
                        i++; var v = Val(depth + 1);
                        if (o.Map.ContainsKey(k)) o.Duplicate = k; else o.Keys.Add(k);
                        o.Map[k] = v; Ws();
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        if (i < s.Length && s[i] == '}') { i++; return o; }
                        throw Err("expected , or }");
                    }
                }
                if (c == '[')
                {
                    i++; var a = new List<object>();
                    while (true)
                    {
                        Ws(); if (i < s.Length && s[i] == ']') { i++; return a; }
                        a.Add(Val(depth + 1)); Ws();
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        if (i < s.Length && s[i] == ']') { i++; return a; }
                        throw Err("expected , or ]");
                    }
                }
                if (c == '"') return Str();
                foreach (var (w, v) in new (string, object)[] { ("true", true), ("false", false), ("null", null) })
                    if (string.CompareOrdinal(s, i, w, 0, w.Length) == 0) { i += w.Length; return v; }
                int b = i; while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                if (i > b && double.TryParse(s.Substring(b, i - b), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
                i = b; throw Err($"unexpected character '{c}'");
            }
            string Str()
            {
                var sb = new StringBuilder(); i++;
                while (true)
                {
                    if (i >= s.Length || s[i] == '\n') throw Err("string is not closed");
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (i >= s.Length) throw Err("string is not closed");
                    c = s[i++];
                    switch (c)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var u)) throw Err("bad \\u escape");
                            sb.Append((char)u); i += 4; break;
                        default: sb.Append(c); break;
                    }
                }
            }
        }
        public static object Parse(string text) => new P { s = text }.Doc();
    }

    /// <summary>A value with its path. Reading the wrong type records an issue and returns a default.</summary>
    public readonly struct Node
    {
        public readonly object V; public readonly string Path; readonly List<Issue> issues;
        public Node(object v, string path, List<Issue> list) { if (v is Placed p) { v = p.V; path = p.Path; } V = v; Path = path; issues = list; }
        public bool Exists => V != null;
        public bool IsObj => V is JObj; public bool IsArr => V is List<object>; public bool IsNum => V is double; public bool IsStr => V is string;
        static string Kind(object v) => v == null ? "nothing" : v is JObj ? "an object" : v is List<object> ? "a list" : v is string s ? $"\"{s}\"" : v is bool ? "true/false" : "a number";

        public void Error(string m, string hint = null) => issues.Add(new Issue { Level = "error", Path = Path, Message = m, Hint = hint });
        public void Warn(string m, string hint = null) => issues.Add(new Issue { Level = "warning", Path = Path, Message = m, Hint = hint });

        public Node this[string key]
        {
            get
            {
                string p = Path.Length == 0 ? key : Path + "." + key;
                if (V is JObj o) { o.Used.Add(key); o.Map.TryGetValue(key, out var v); return new Node(v, p, issues); }
                return new Node(null, p, issues);
            }
        }
        public IEnumerable<KeyValuePair<string, Node>> Fields()
        {
            if (V == null) yield break;
            if (!(V is JObj o)) { Error($"expected an object, got {Kind(V)}"); yield break; }
            foreach (var k in o.Keys) yield return new KeyValuePair<string, Node>(k, this[k]);
        }
        public List<Node> Items()
        {
            var r = new List<Node>();
            if (V == null) return r;
            if (!(V is List<object> a)) { Error($"expected a list, got {Kind(V)}"); return r; }
            for (int i = 0; i < a.Count; i++) r.Add(new Node(a[i], $"{Path}[{i}]", issues));
            return r;
        }
        public float Num(float def, float min = float.MinValue, float max = float.MaxValue)
        {
            if (V == null) return def;
            if (!(V is double d)) { Error($"expected a number, got {Kind(V)}"); return def; }
            if ((float)d < min || (float)d > max) { Error($"{d.ToString(CultureInfo.InvariantCulture)} is out of range", $"use {min}..{max}"); return (float)Math.Min(max, Math.Max(min, d)); }
            return (float)d;
        }
        public string Str(string def = null)
        {
            if (V == null) return def;
            if (V is string s) return s;
            Error($"expected text, got {Kind(V)}"); return def;
        }
        public bool Bool(bool def)
        {
            if (V == null) return def;
            if (V is bool b) return b;
            Error($"expected true or false, got {Kind(V)}"); return def;
        }
        const double Most = 1e9; // past this, distances between points overflow
        /// <summary>A list of exactly n numbers, or null when missing or wrong.</summary>
        public float[] Nums(int n, string what)
        {
            if (V == null) return null;
            if (V is List<object> a && a.Count == n && a.TrueForAll(x => x is double))
            {
                foreach (double x in a) if (!(Math.Abs(x) <= Most)) { Error($"{x.ToString(CultureInfo.InvariantCulture)} is out of range", $"use -{Most:0}..{Most:0}"); return null; }
                return a.ConvertAll(x => (float)(double)x).ToArray();
            }
            Error($"expected {what}, got {Kind(V)}"); return null;
        }
        public List<float[]> Points(int min)
        {
            var r = new List<float[]>();
            foreach (var it in Items()) { var p = it.Nums(2, "a point [x, y]"); if (p != null) r.Add(p); else if (!it.Exists) it.Error("expected a point [x, y], got nothing"); }
            if (V != null && r.Count < min) Error($"needs at least {min} points, got {r.Count}");
            return r;
        }
        /// <summary>Report keys nobody asked for. Call after reading an object.</summary>
        public void Done()
        {
            if (!(V is JObj o)) return;
            if (o.Duplicate != null) Error($"key \"{o.Duplicate}\" appears twice");
            foreach (var k in o.Keys)
                if (!o.Used.Contains(k)) Error($"unknown key \"{k}\"", "known keys: " + string.Join(", ", o.Used));
        }
    }

    public static class Names
    {
        /// <summary>The closest known name, for "did you mean" hints.</summary>
        public static string Hint(string name, IEnumerable<string> known)
        {
            string best = null; int bd = int.MaxValue;
            foreach (var k in known) { int d = Distance(name.ToLowerInvariant(), k.ToLowerInvariant()); if (d < bd) { bd = d; best = k; } }
            return best != null && bd <= Math.Max(2, name.Length / 2) ? $"did you mean \"{best}\"?" : null;
        }
        static int Distance(string a, string b)
        {
            var p = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) p[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int diag = p[0]; p[0] = i;
                for (int j = 1; j <= b.Length; j++) { int t = p[j]; p[j] = Math.Min(Math.Min(p[j], p[j - 1]) + 1, diag + (a[i - 1] == b[j - 1] ? 0 : 1)); diag = t; }
            }
            return p[b.Length];
        }
    }
}
