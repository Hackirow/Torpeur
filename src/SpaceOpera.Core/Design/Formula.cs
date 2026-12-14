namespace SpaceOpera.Core.Design;

using System.Globalization;

/// <summary>
/// Petites formules des fiches de modules (canon n° 890, rayon n° 927-928) : nombres, identifiants (dimensions, taille,
/// propriétés déjà calculées), + − × ÷, parenthèses, fonctions ceil, floor, min, max. Évaluation déterministe.
/// </summary>
public static class Formula
{
    public static double Evaluate(string text, IReadOnlyDictionary<string, double> vars)
    {
        int pos = 0;
        double value = Sum(text, ref pos, vars);
        Skip(text, ref pos);
        if (pos < text.Length) throw new FormatException($"Formule « {text} » : caractère inattendu à la position {pos}");
        return value;
    }

    /// <summary>Identifiants employés par la formule (contrôle du catalogue).</summary>
    public static IEnumerable<string> Identifiers(string text)
    {
        for (int i = 0; i < text.Length;)
        {
            if (char.IsLetter(text[i]) || text[i] == '_')
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                string id = text[start..i];
                if (id is not ("ceil" or "floor" or "min" or "max")) yield return id;
            }
            else i++;
        }
    }

    private static void Skip(string t, ref int p) { while (p < t.Length && char.IsWhiteSpace(t[p])) p++; }

    private static double Sum(string t, ref int p, IReadOnlyDictionary<string, double> v)
    {
        double a = Product(t, ref p, v);
        while (true)
        {
            Skip(t, ref p);
            if (p < t.Length && t[p] is '+' or '-') { char op = t[p++]; double b = Product(t, ref p, v); a = op == '+' ? a + b : a - b; }
            else return a;
        }
    }

    private static double Product(string t, ref int p, IReadOnlyDictionary<string, double> v)
    {
        double a = Unary(t, ref p, v);
        while (true)
        {
            Skip(t, ref p);
            if (p < t.Length && t[p] is '*' or '/') { char op = t[p++]; double b = Unary(t, ref p, v); a = op == '*' ? a * b : a / b; }
            else return a;
        }
    }

    private static double Unary(string t, ref int p, IReadOnlyDictionary<string, double> v)
    {
        Skip(t, ref p);
        if (p < t.Length && t[p] == '-') { p++; return -Unary(t, ref p, v); }
        return Atom(t, ref p, v);
    }

    private static double Atom(string t, ref int p, IReadOnlyDictionary<string, double> v)
    {
        Skip(t, ref p);
        if (p >= t.Length) throw new FormatException($"Formule « {t} » incomplète");
        if (t[p] == '(')
        {
            p++;
            double inner = Sum(t, ref p, v);
            Expect(t, ref p, ')');
            return inner;
        }
        if (char.IsDigit(t[p]) || t[p] == '.')
        {
            int start = p;
            while (p < t.Length && (char.IsDigit(t[p]) || t[p] == '.')) p++;
            return double.Parse(t[start..p], CultureInfo.InvariantCulture);
        }
        if (char.IsLetter(t[p]) || t[p] == '_')
        {
            int start = p;
            while (p < t.Length && (char.IsLetterOrDigit(t[p]) || t[p] == '_')) p++;
            string id = t[start..p];
            Skip(t, ref p);
            if (p < t.Length && t[p] == '(')
            {
                p++;
                var args = new List<double> { Sum(t, ref p, v) };
                Skip(t, ref p);
                while (p < t.Length && t[p] == ',') { p++; args.Add(Sum(t, ref p, v)); Skip(t, ref p); }
                Expect(t, ref p, ')');
                return id switch
                {
                    "ceil" => Math.Ceiling(args[0]),
                    "floor" => Math.Floor(args[0]),
                    "min" => args.Min(),
                    "max" => args.Max(),
                    _ => throw new FormatException($"Formule « {t} » : fonction inconnue {id}"),
                };
            }
            return v.TryGetValue(id, out double x) ? x : throw new KeyNotFoundException($"Formule « {t} » : {id} inconnu");
        }
        throw new FormatException($"Formule « {t} » : caractère inattendu {t[p]}");
    }

    private static void Expect(string t, ref int p, char c)
    {
        Skip(t, ref p);
        if (p >= t.Length || t[p] != c) throw new FormatException($"Formule « {t} » : « {c} » attendu");
        p++;
    }
}
