using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace DiscordMessageAPI.Tests;

public record ArmaCallbackMessage(string Name, string Function, string Data);

public sealed unsafe class ExtensionHost : IDisposable
{
    private const int OutputBufferSize = 10240; // Standard Arma 3 buffer size
    private readonly nint _libHandle;

    private readonly delegate* unmanaged<byte*, int, void> _rvExtensionVersion;
    private readonly delegate* unmanaged<byte*, int, byte*, void> _rvExtension;
    private readonly delegate* unmanaged<byte*, int, byte*, byte**, int, int> _rvExtensionArgs;
    private readonly delegate* unmanaged<delegate* unmanaged[Cdecl]<byte*, byte*, byte*, int>, void> _rvRegisterCallback;

    public ExtensionHost(string libraryPath)
    {
        _libHandle = NativeLibrary.Load(libraryPath);

        if (NativeLibrary.TryGetExport(_libHandle, "RVExtensionVersion", out nint verPtr))
            _rvExtensionVersion = (delegate* unmanaged<byte*, int, void>)verPtr;

        if (NativeLibrary.TryGetExport(_libHandle, "RVExtension", out nint extPtr))
            _rvExtension = (delegate* unmanaged<byte*, int, byte*, void>)extPtr;

        if (NativeLibrary.TryGetExport(_libHandle, "RVExtensionArgs", out nint argsPtr))
            _rvExtensionArgs = (delegate* unmanaged<byte*, int, byte*, byte**, int, int>)argsPtr;

        if (NativeLibrary.TryGetExport(_libHandle, "RVExtensionRegisterCallback", out nint cbPtr))
        {
            _rvRegisterCallback = (delegate* unmanaged<delegate* unmanaged[Cdecl]<byte*, byte*, byte*, int>, void>)cbPtr;
            _rvRegisterCallback(&MockArmaCallback);
        }
    }

    public bool HasExport(string name) => NativeLibrary.TryGetExport(_libHandle, name, out _);

    public string CallVersion()
    {
        if (_rvExtensionVersion == null) throw new MissingMethodException("RVExtensionVersion not exported");

        byte* output = stackalloc byte[OutputBufferSize];
        output[0] = 0;
        _rvExtensionVersion(output, OutputBufferSize);
        return Marshal.PtrToStringUTF8((nint)output) ?? string.Empty;
    }

    public string CallExtension(string function)
    {
        if (_rvExtension == null) throw new MissingMethodException("RVExtension not exported");

        byte* output = stackalloc byte[OutputBufferSize];
        output[0] = 0;

        byte[] fnBytes = Encoding.UTF8.GetBytes(function + '\0');
        fixed (byte* fnPtr = fnBytes)
        {
            _rvExtension(output, OutputBufferSize, fnPtr);
        }

        return Marshal.PtrToStringUTF8((nint)output) ?? string.Empty;
    }

    public (int ReturnCode, string Output) CallExtensionArgs(string function, params string[] args)
    {
        if (_rvExtensionArgs == null) throw new MissingMethodException("RVExtensionArgs not exported");

        byte* output = stackalloc byte[OutputBufferSize];
        output[0] = 0;

        byte[] fnBytes = Encoding.UTF8.GetBytes(function + '\0');
        nint* argv = stackalloc nint[args.Length];

        try
        {
            for (int i = 0; i < args.Length; i++)
                argv[i] = Marshal.StringToCoTaskMemUTF8(args[i]);

            fixed (byte* fnPtr = fnBytes)
            {
                int code = _rvExtensionArgs(output, OutputBufferSize, fnPtr, (byte**)argv, args.Length);
                return (code, Marshal.PtrToStringUTF8((nint)output) ?? string.Empty);
            }
        }
        finally
        {
            for (int i = 0; i < args.Length; i++)
                if (argv[i] != nint.Zero) Marshal.FreeCoTaskMem(argv[i]);
        }
    }

    public static readonly Queue<ArmaCallbackMessage> callbacks = [];

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int MockArmaCallback(byte* name, byte* function, byte* data)
    {
        var nameStr = Marshal.PtrToStringUTF8((nint)name) ?? "";
        var functionStr = Marshal.PtrToStringUTF8((nint)function) ?? "";
        var dataStr = Marshal.PtrToStringUTF8((nint)data) ?? "";
        callbacks.Enqueue(new(nameStr, functionStr, dataStr));

        return 0; // Arma 3 returns 0 when callback queue accepts the message
    }

    public void Dispose()
    {
        NativeLibrary.Free(_libHandle);
    }
}
