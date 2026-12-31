using System.Globalization;
using System.Text;

namespace CloudFri.Api.Services;

/// <summary>流程表单计算字段：求和（sum 指定字段）与人民币大写（upper 指定金额字段）。
/// 前端填写时实时计算并随记录保存，后端建/改记录时按字段配置复算一遍，保证下载与历史一致。</summary>
public static class FormCalc
{
    public record CalcCfg(string Kind, List<string>? Fields = null, string? Field = null);

    public static double Num(IReadOnlyDictionary<string, string> values, string name) =>
        values.TryGetValue(name, out var v)
        && double.TryParse(v.Replace(",", "").Replace("￥", "").Replace("¥", "").Trim(),
            NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>按字段配置顺序计算 calc 字段（大写可引用先算出的合计），原地写回 values。</summary>
    public static void Apply(IEnumerable<(string Name, CalcCfg? Calc)> fields,
        Dictionary<string, string> values)
    {
        foreach (var (name, calc) in fields)
        {
            if (calc == null) continue;
            values[name] = calc.Kind switch
            {
                "sum" => (calc.Fields ?? new()).Sum(f => Num(values, f))
                    .ToString("0.00", CultureInfo.InvariantCulture),
                "upper" => UpperRmb(calc.Field != null ? Num(values, calc.Field) : 0),
                _ => values.GetValueOrDefault(name, "")
            };
        }
    }

    /// <summary>人民币大写：1234.56 -> 壹仟贰佰叁拾肆元伍角陆分；0 -> 零元整；负数加「负」。</summary>
    public static string UpperRmb(double amount)
    {
        if (amount == 0) return "零元整";
        var neg = amount < 0;
        var cents = (long)Math.Round(Math.Abs(amount) * 100, MidpointRounding.AwayFromZero);
        var yuan = cents / 100;
        var jiao = (int)(cents / 10 % 10);
        var fen = (int)(cents % 10);
        var sb = new StringBuilder();
        if (neg) sb.Append('负');
        if (yuan > 0) sb.Append(IntUpper(yuan)).Append('元');
        else if (jiao == 0 && fen == 0) sb.Append("零元");
        if (jiao == 0 && fen == 0) sb.Append('整');
        else
        {
            if (jiao > 0) sb.Append(Digits[jiao]).Append('角');
            else if (yuan > 0 && fen > 0) sb.Append('零');
            if (fen > 0) sb.Append(Digits[fen]).Append('分');
            else sb.Append('整');
        }
        return sb.ToString();
    }

    private static readonly string[] Digits = { "零", "壹", "贰", "叁", "肆", "伍", "陆", "柒", "捌", "玖" };
    private static readonly string[] SmallUnits = { "", "拾", "佰", "仟" };
    private static readonly string[] BigUnits = { "", "万", "亿", "兆" };

    private static string IntUpper(long n)
    {
        // 逐位处理：零只在中间连续零时出现一次，节末尾零不读、整节为零补一个零
        var digits = n.ToString();
        var sb = new StringBuilder();
        var zeroPending = false;
        for (var i = 0; i < digits.Length; i++)
        {
            var pos = digits.Length - 1 - i; // 个位=0
            var d = digits[i] - '0';
            if (d == 0)
            {
                if (pos % 4 == 0 && pos > 0)
                {
                    // 节首位（万/亿位）为零：整节非零才读大单位
                    var section = (int)(n / (long)Math.Pow(10, pos) % 10000);
                    if (section > 0) { sb.Append(BigUnits[pos / 4]); zeroPending = false; }
                    else if (sb.Length > 0) zeroPending = true;
                }
                else if (sb.Length > 0) zeroPending = true;
                continue;
            }
            if (zeroPending) { sb.Append('零'); zeroPending = false; }
            sb.Append(Digits[d]).Append(SmallUnits[pos % 4]);
            if (pos % 4 == 0 && pos > 0) sb.Append(BigUnits[pos / 4]);
        }
        return sb.ToString();
    }

}
