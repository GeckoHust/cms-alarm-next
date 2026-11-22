using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace CmsAlarmNext.Infrastructure.Database;

/// <summary>
/// Mã hoá mật khẩu CSDL bằng DPAPI phạm vi máy (<c>CRYPTPROTECT_LOCAL_MACHINE</c>) — DB-01, thay khoá AES viết cứng của VMS.Server.
/// Mọi tiến trình trên CÙNG máy giải mã được (giao diện chạy bằng tài khoản người dùng, service chạy LocalSystem); chép tệp sang máy khác
/// thì không giải mã được (chủ ý — phải nhập lại mật khẩu). Gọi thẳng crypt32 để không thêm gói NuGet (Infrastructure là net10.0).
/// </summary>
[SupportedOSPlatform("windows")]
public static class MachinePasswordProtector
{
    /// <summary>Tiền tố định dạng lưu — đổi cách mã hoá về sau thì thêm tiền tố mới, vẫn đọc được tiền tố cũ.</summary>
    public const string Prefix = "dpapi-machine:";

    // Không bí mật: chỉ tách dữ liệu của ứng dụng này với dữ liệu DPAPI phạm vi máy của ứng dụng khác
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("CMSAlarmNext.dbconfig.v1");

    private const int CryptProtectUiForbidden = 0x1;
    private const int CryptProtectLocalMachine = 0x4;

    public static string Protect(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var plain = Encoding.UTF8.GetBytes(password);
        try
        {
            return Prefix + Convert.ToBase64String(Transform(plain, protect: true));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <exception cref="DatabaseConfigurationException">Sai định dạng hoặc không giải mã được (tệp từ máy khác, bị sửa).</exception>
    public static string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new DatabaseConfigurationException("Mật khẩu CSDL trong tệp cấu hình không đúng định dạng");
        }

        byte[] cipher;
        try
        {
            cipher = Convert.FromBase64String(stored[Prefix.Length..]);
        }
        catch (FormatException ex)
        {
            throw new DatabaseConfigurationException("Mật khẩu CSDL trong tệp cấu hình không đúng định dạng", ex);
        }

        byte[] plain;
        try
        {
            plain = Transform(cipher, protect: false);
        }
        catch (CryptographicException ex)
        {
            throw new DatabaseConfigurationException(
                "Không giải mã được mật khẩu CSDL (tệp cấu hình tạo trên máy khác hoặc đã bị sửa) — nhập lại trong hộp Cấu hình CSDL", ex);
        }

        try
        {
            return Encoding.UTF8.GetString(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static byte[] Transform(byte[] input, bool protect)
    {
        var inputHandle = GCHandle.Alloc(input, GCHandleType.Pinned);
        var entropyHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        var output = default(DataBlob);
        try
        {
            var dataIn = new DataBlob { Size = input.Length, Data = inputHandle.AddrOfPinnedObject() };
            var entropy = new DataBlob { Size = Entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };
            var ok = protect
                ? CryptProtectData(ref dataIn, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero,
                    CryptProtectUiForbidden | CryptProtectLocalMachine, out output)
                : CryptUnprotectData(ref dataIn, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output);
            if (!ok)
            {
                throw new CryptographicException(Marshal.GetLastPInvokeError());
            }

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            if (output.Data != IntPtr.Zero)
            {
                // Bản giải mã nằm trong bộ nhớ do DPAPI cấp: xoá trước khi trả lại
                Marshal.Copy(new byte[output.Size], 0, output.Data, output.Size);
                LocalFree(output.Data);
            }

            inputHandle.Free();
            entropyHandle.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn, IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr LocalFree(IntPtr handle);
}
