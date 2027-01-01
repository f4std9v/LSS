using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace LanShareSharp.Services;

/// <summary>
/// Windows DPAPI（当前用户范围）加密/解密敏感文本，用于保存阿里云 AccessKey Secret。
/// 仅当前 Windows 用户能解密；拷走 ui-settings.json 也无法还原明文。
/// </summary>
public static class SecretProtector
{
    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static string Protect(string? plainText)
    {
        if (string.IsNullOrEmpty(plainText)) return string.Empty;

        var inputBytes = Encoding.UTF8.GetBytes(plainText);
        var inputPtr = Marshal.AllocHGlobal(inputBytes.Length);
        DataBlob output = default;

        try
        {
            Marshal.Copy(inputBytes, 0, inputPtr, inputBytes.Length);
            var input = new DataBlob { Size = inputBytes.Length, Data = inputPtr };
            if (!CryptProtectData(ref input, "LanShareSharp.AliyunDns", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows DPAPI 加密失败");

            var protectedBytes = new byte[output.Size];
            Marshal.Copy(output.Data, protectedBytes, 0, output.Size);
            return Convert.ToBase64String(protectedBytes);
        }
        finally
        {
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            Marshal.FreeHGlobal(inputPtr);
            Array.Clear(inputBytes, 0, inputBytes.Length);
        }
    }

    public static string Unprotect(string? protectedBase64)
    {
        if (string.IsNullOrWhiteSpace(protectedBase64)) return string.Empty;

        byte[] inputBytes;
        try
        {
            inputBytes = Convert.FromBase64String(protectedBase64);
        }
        catch (FormatException)
        {
            return string.Empty;
        }

        if (inputBytes.Length == 0) return string.Empty;

        var inputPtr = Marshal.AllocHGlobal(inputBytes.Length);
        DataBlob output = default;

        try
        {
            Marshal.Copy(inputBytes, 0, inputPtr, inputBytes.Length);
            var input = new DataBlob { Size = inputBytes.Length, Data = inputPtr };
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
                return string.Empty;

            var plainBytes = new byte[output.Size];
            Marshal.Copy(output.Data, plainBytes, 0, output.Size);
            var text = Encoding.UTF8.GetString(plainBytes);
            Array.Clear(plainBytes, 0, plainBytes.Length);
            return text;
        }
        finally
        {
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            Marshal.FreeHGlobal(inputPtr);
            Array.Clear(inputBytes, 0, inputBytes.Length);
        }
    }
}
