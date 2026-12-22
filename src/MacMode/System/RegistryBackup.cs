using MacMode.Core;
using Microsoft.Win32;

namespace MacMode.Sys;

/// <summary>HKCU değerlerini yedekler ve birebir geri yazar (yoksa siler).</summary>
internal static class RegistryBackup
{
    public static RegistryValue Capture(string key, string name)
    {
        var r = new RegistryValue { Key = key, Name = name };
        using var k = Registry.CurrentUser.OpenSubKey(key);
        r.KeyExisted = k != null;
        var v = k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (v == null) return r;
        r.Existed = true;
        if (v is int i) r.Number = i; else r.Text = v.ToString();
        r.Expand = k!.GetValueKind(name) == RegistryValueKind.ExpandString;
        return r;
    }

    public static void Restore(RegistryValue r)
    {
        if (!r.Existed)
        {
            var empty = false;
            using (var e = Registry.CurrentUser.OpenSubKey(r.Key, true))
            {
                e?.DeleteValue(r.Name, false);
                empty = e is { ValueCount: 0, SubKeyCount: 0 };
            }
            // Anahtarı biz oluşturduysak ve içi boşsa kaldır; başkasının verisine dokunma.
            if (!r.KeyExisted && empty) Registry.CurrentUser.DeleteSubKey(r.Key, false);
            return;
        }
        using var k = Registry.CurrentUser.CreateSubKey(r.Key);
        if (r.Number is { } n) k.SetValue(r.Name, n, RegistryValueKind.DWord);
        else k.SetValue(r.Name, r.Text ?? "", r.Expand ? RegistryValueKind.ExpandString : RegistryValueKind.String);
    }
}
