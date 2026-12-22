using System.Globalization;

namespace MacMode.Core;

/// <summary>
/// Spotlight için küçük, güvenli ifade değerlendirici (özyinelemeli iniş; kod çalıştırmaz).
/// Hem "3,5" hem "3.5" ondalık sayılır. "200+15%" → 230, "200*15%" → 30.
/// </summary>
public static class Calculator
{
    public static bool TryEvaluate(string text, out double result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200) return false;
        var p = new Parser(text);
        try
        {
            var v = p.ParseAll();
            // Yalın bir sayı ("2024") hesap değildir; arama metni sayılır.
            if (!p.SawOperation || double.IsNaN(v) || double.IsInfinity(v)) return false;
            result = v;
            return true;
        }
        catch (FormatException) { return false; }
    }

    public static string Format(double v, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (v == 0) return "0";
        var abs = Math.Abs(v);
        if (abs >= 1e15 || abs < 1e-9) return v.ToString("0.########E+0", culture);
        // 0.1+0.2 → 0,3 (ikili kesir artığını gösterme)
        var decimals = Math.Clamp(12 - (int)Math.Floor(Math.Log10(Math.Max(abs, 1))), 0, 10);
        return Math.Round(v, decimals).ToString("#,0." + new string('#', 10), culture);
    }

    private sealed class Parser(string s)
    {
        private int _i;
        private int _depth;
        public bool SawOperation { get; private set; }

        public double ParseAll()
        {
            var v = Sum();
            Skip();
            if (_i != s.Length) throw new FormatException();
            return v;
        }

        private double Sum()
        {
            if (++_depth > 64) throw new FormatException();
            var v = Product(out _);
            while (true)
            {
                if (Eat('+')) { SawOperation = true; var r = Product(out var pct); v += pct ? v * r : r; }
                else if (Eat('-') || Eat('−')) { SawOperation = true; var r = Product(out var pct); v -= pct ? v * r : r; }
                else { _depth--; return v; }
            }
        }

        /// <param name="percent">Terim yalnızca "15%" gibi bir yüzdeyse true.</param>
        private double Product(out bool percent)
        {
            var v = Unary(out percent);
            while (true)
            {
                if (Eat('*') || Eat('×') || Eat('·')) { SawOperation = true; v *= Unary(out _); percent = false; }
                else if (Eat('/') || Eat('÷')) { SawOperation = true; v /= Unary(out _); percent = false; }
                else return v;
            }
        }

        private double Unary(out bool percent)
        {
            if (Eat('-') || Eat('−'))
            {
                if (++_depth > 64) throw new FormatException();
                var v = -Unary(out percent);
                _depth--;
                return v;
            }
            return Power(out percent);
        }

        private double Power(out bool percent)
        {
            var v = Atom();
            percent = false;
            if (Eat('%')) { SawOperation = true; percent = true; return v / 100; }
            if (Eat('^'))
            {
                SawOperation = true;
                if (++_depth > 64) throw new FormatException();
                v = Math.Pow(v, Unary(out _)); // sağdan birleşmeli: 2^3^2 = 512
                _depth--;
            }
            return v;
        }

        private double Atom()
        {
            Skip();
            if (_i >= s.Length) throw new FormatException();
            var c = s[_i];
            if (c == '(')
            {
                _i++;
                var v = Sum();
                if (!Eat(')')) throw new FormatException();
                return v;
            }
            if (c == 'π') { _i++; return Math.PI; }
            if (c == '√') { _i++; SawOperation = true; return Math.Sqrt(Atom()); }
            if (char.IsAsciiDigit(c) || c is '.' or ',') return Number();
            if (char.IsAsciiLetter(c))
            {
                var start = _i;
                while (_i < s.Length && char.IsAsciiLetter(s[_i])) _i++;
                var name = s[start.._i].ToLowerInvariant();
                if (name == "pi") return Math.PI;
                if (name == "e") return Math.E;
                Func<double, double> f = name switch
                {
                    "sqrt" or "kok" => Math.Sqrt,
                    "sin" => Math.Sin,
                    "cos" => Math.Cos,
                    "tan" => Math.Tan,
                    "ln" => Math.Log,
                    "log" => Math.Log10,
                    "abs" => Math.Abs,
                    _ => throw new FormatException(),
                };
                Skip();
                if (_i >= s.Length || s[_i] != '(') throw new FormatException();
                SawOperation = true;
                return f(Atom());
            }
            throw new FormatException();
        }

        private double Number()
        {
            var start = _i;
            while (_i < s.Length && (char.IsAsciiDigit(s[_i]) || s[_i] is '.' or ',')) _i++;
            var t = s[start.._i];
            int dots = t.Count(c => c == '.'), commas = t.Count(c => c == ',');
            if (dots > 0 && commas > 0)
            {
                // İkisi birden varsa sonda olan ondalık, diğeri binlik ayırıcıdır.
                t = t.LastIndexOf(',') > t.LastIndexOf('.')
                    ? t.Replace(".", "").Replace(',', '.')
                    : t.Replace(",", "");
            }
            else if (commas == 1) t = t.Replace(',', '.');
            else if (dots > 1 || commas > 1) t = t.Replace(".", "").Replace(",", ""); // 1.000.000
            return double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)
                ? v : throw new FormatException();
        }

        private bool Eat(char c)
        {
            Skip();
            if (_i < s.Length && s[_i] == c) { _i++; return true; }
            return false;
        }

        private void Skip() { while (_i < s.Length && char.IsWhiteSpace(s[_i])) _i++; }
    }
}
