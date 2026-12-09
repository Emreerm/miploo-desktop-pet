using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Miploo.App.Platform.Windows;

/// <summary>The package's startup task through raw WinRT activation, without a projection (so the app stays
/// <c>net11.0</c> and the zip unchanged): <c>RoGetActivationFactory("Windows.ApplicationModel.StartupTask",
/// IStartupTaskStatics)</c>, then <c>GetAsync(taskId)</c>; the task's <c>get_State</c>, <c>RequestEnableAsync</c> and
/// <c>Disable</c> are called by vtable slot. Every pointer is obtained by <c>QueryInterface</c> for the exact interface
/// id before a method of that interface is called, every HRESULT is checked, every null result is an error, and every
/// reference taken is released. An asynchronous operation is waited for by reading its <c>IAsyncInfo.Status</c> every
/// 20 ms for at most 10 s (<see cref="AsyncWait"/>), then <c>GetResults</c>, so no completion delegate is needed. Every
/// call runs in the multithreaded apartment (a pool thread when the caller is a single-threaded one, such as the UI
/// thread), so the task object is only ever used from that apartment. For a packaged desktop app
/// <c>RequestEnableAsync</c> shows no consent prompt and needs no particular thread (Microsoft's StartupTask
/// documentation; the UI-thread rule is for UWP apps). The task is opened on first use; failures throw
/// (<see cref="COMException"/> and the like), which <see cref="PackagedStartWithWindows"/> turns into "unavailable for
/// the session".</summary>
/// <remarks>Interface ids and vtable slots are taken from the Windows SDK 10.0.14393 headers
/// (<c>winrt/Windows.ApplicationModel.h</c>: the C vtable structs of IStartupTask, IStartupTaskStatics and
/// <c>__FIAsyncOperation_1_Windows__CApplicationModel__CStartupTask[State]</c>; <c>winrt/asyncinfo.h</c>: IAsyncInfoVtbl).
/// Slots 0-5 are IInspectable's: QueryInterface, AddRef, Release, GetIids, GetRuntimeClassName, GetTrustLevel.</remarks>
[SupportedOSPlatform("windows")]
public sealed unsafe class WindowsStartupTask : IStartupTask
{
    private const string ClassName = "Windows.ApplicationModel.StartupTask";

    /// <summary>E_POINTER: a call succeeded but gave no object.</summary>
    private const int NoObject = unchecked((int)0x80004003);

    /// <summary>E_FAIL.</summary>
    private const int Failed = unchecked((int)0x80004005);

    private static readonly Guid StaticsId = new("EE5B60BD-A148-41A7-B26E-E8B88A1E62F8");
    private static readonly Guid TaskInterfaceId = new("F75C23C8-B5F2-4F6C-88DD-36CB1D599D17");
    private static readonly Guid TaskOperationId = new("CBEC7A4E-A046-5330-873D-0FCE228792FA");
    private static readonly Guid StateOperationId = new("5239A934-80E2-518F-B819-1F316F379A3F");
    private static readonly Guid AsyncInfoId = new("00000036-0000-0000-C000-000000000046");

    // IUnknown
    private const int QueryInterfaceSlot = 0;
    private const int ReleaseSlot = 2;

    // IStartupTaskStatics: GetForCurrentPackageAsync 6, GetAsync 7
    private const int StaticsGetAsyncSlot = 7;

    // IStartupTask: RequestEnableAsync 6, Disable 7, get_State 8, get_TaskId 9
    private const int TaskRequestEnableAsyncSlot = 6;
    private const int TaskDisableSlot = 7;
    private const int TaskGetStateSlot = 8;

    // IAsyncOperation<T>: put_Completed 6, get_Completed 7, GetResults 8
    private const int OperationGetResultsSlot = 8;

    // IAsyncInfo: get_Id 6, get_Status 7, get_ErrorCode 8, Cancel 9, Close 10
    private const int InfoGetStatusSlot = 7;
    private const int InfoGetErrorCodeSlot = 8;
    private const int InfoCancelSlot = 9;
    private const int InfoCloseSlot = 10;

    private readonly string _taskId;
    private readonly Lock _lock = new();

    /// <summary>The task's IStartupTask, held for the life of the app once opened.</summary>
    private nint _task;

    public WindowsStartupTask(string taskId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(taskId);
        _taskId = taskId;
    }

    public StartupTaskState State => InMultithreadedApartment(() =>
    {
        var task = Task();
        int state;
        Check(((delegate* unmanaged<nint, int*, int>)Slot(task, TaskGetStateSlot))(task, &state));
        return (StartupTaskState)state;
    });

    public StartupTaskState RequestEnable() => InMultithreadedApartment(() =>
    {
        var task = Task();
        nint returned = 0;
        Check(((delegate* unmanaged<nint, nint*, int>)Slot(task, TaskRequestEnableAsyncSlot))(task, &returned));
        var operation = QueryAndRelease(returned, StateOperationId);
        try
        {
            using var info = Waited(operation);
            int state;
            Check(((delegate* unmanaged<nint, int*, int>)Slot(operation, OperationGetResultsSlot))(operation, &state));
            return (StartupTaskState)state;
        }
        finally
        {
            Release(operation);
        }
    });

    public void Disable() => InMultithreadedApartment(() =>
    {
        var task = Task();
        Check(((delegate* unmanaged<nint, int>)Slot(task, TaskDisableSlot))(task));
        return 0;
    });

    /// <summary>The task's IStartupTask, opened once.</summary>
    private nint Task()
    {
        lock (_lock)
        {
            if (_task == 0)
            {
                _task = Open();
            }
            return _task;
        }
    }

    private nint Open()
    {
        var className = CreateString(ClassName);
        nint statics = 0;
        try
        {
            var id = StaticsId;
            Check(NativeMethods.RoGetActivationFactory(className, &id, &statics));
            NotNull(statics);
            return GetTask(statics);
        }
        finally
        {
            Release(statics);
            _ = NativeMethods.WindowsDeleteString(className);
        }
    }

    private nint GetTask(nint statics)
    {
        var taskId = CreateString(_taskId);
        try
        {
            nint returned = 0;
            Check(((delegate* unmanaged<nint, nint, nint*, int>)Slot(statics, StaticsGetAsyncSlot))(statics, taskId, &returned));
            var operation = QueryAndRelease(returned, TaskOperationId);
            try
            {
                using var info = Waited(operation);
                nint task = 0;
                Check(((delegate* unmanaged<nint, nint*, int>)Slot(operation, OperationGetResultsSlot))(operation, &task));
                // The result is the class's default interface; it is asked for by id all the same.
                return QueryAndRelease(task, TaskInterfaceId);
            }
            finally
            {
                Release(operation);
            }
        }
        finally
        {
            _ = NativeMethods.WindowsDeleteString(taskId);
        }
    }

    /// <summary>Waits until the operation is no longer running; throws when it failed, was cancelled or took longer
    /// than the bound (it is then cancelled). The returned IAsyncInfo is closed and released when disposed, after
    /// the caller has read the results.</summary>
    private static AsyncInfo Waited(nint operation)
    {
        var info = new AsyncInfo(Query(operation, AsyncInfoId));
        try
        {
            switch (AsyncWait.Until(info.Status, () => Thread.Sleep(AsyncWait.Pause)))
            {
                case AsyncWaitResult.Completed:
                    return info;
                case AsyncWaitResult.Canceled:
                    throw new OperationCanceledException("The startup task operation was cancelled.");
                case AsyncWaitResult.TimedOut:
                    info.Cancel();
                    throw new TimeoutException("The startup task did not answer in time.");
                default:
                    var error = info.ErrorCode();
                    // An error status carries a failure code; E_FAIL when it does not.
                    Marshal.ThrowExceptionForHR(error < 0 ? error : Failed);
                    throw new COMException("The startup task operation failed.", Failed);
            }
        }
        catch
        {
            info.Dispose();
            throw;
        }
    }

    /// <summary>An IAsyncInfo reference.</summary>
    private sealed class AsyncInfo(nint pointer) : IDisposable
    {
        public AsyncWaitStatus Status()
        {
            int status;
            Check(((delegate* unmanaged<nint, int*, int>)Slot(pointer, InfoGetStatusSlot))(pointer, &status));
            return (AsyncWaitStatus)status;
        }

        public int ErrorCode()
        {
            int error;
            Check(((delegate* unmanaged<nint, int*, int>)Slot(pointer, InfoGetErrorCodeSlot))(pointer, &error));
            return error;
        }

        public void Cancel() => _ = ((delegate* unmanaged<nint, int>)Slot(pointer, InfoCancelSlot))(pointer);

        public void Dispose()
        {
            _ = ((delegate* unmanaged<nint, int>)Slot(pointer, InfoCloseSlot))(pointer);
            Release(pointer);
        }
    }

    /// <summary>Runs <paramref name="call"/> in the multithreaded apartment: on this thread when it is not a
    /// single-threaded apartment, otherwise on a pool thread, waited for.</summary>
    private static T InMultithreadedApartment<T>(Func<T> call)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            _ = NativeMethods.RoInitialize(NativeMethods.RO_INIT_MULTITHREADED);
            return call();
        }
        return System.Threading.Tasks.Task.Run(() =>
        {
            _ = NativeMethods.RoInitialize(NativeMethods.RO_INIT_MULTITHREADED);
            return call();
        }).GetAwaiter().GetResult();
    }

    /// <summary>A new reference to <paramref name="interfaceId"/> on <paramref name="instance"/>; throws when the
    /// object does not have it.</summary>
    private static nint Query(nint instance, Guid interfaceId)
    {
        NotNull(instance);
        nint result = 0;
        Check(((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(instance, QueryInterfaceSlot))(instance, &interfaceId, &result));
        NotNull(result);
        return result;
    }

    /// <summary><see cref="Query"/>, then releases <paramref name="instance"/> whatever happens.</summary>
    private static nint QueryAndRelease(nint instance, Guid interfaceId)
    {
        try
        {
            return Query(instance, interfaceId);
        }
        finally
        {
            Release(instance);
        }
    }

    private static nint CreateString(string text)
    {
        nint result = 0;
        fixed (char* start = text)
        {
            Check(NativeMethods.WindowsCreateString(start, (uint)text.Length, &result));
        }
        return result;
    }

    private static void* Slot(nint instance, int slot) => (*(void***)instance)[slot];

    private static void Release(nint instance)
    {
        if (instance != 0)
        {
            _ = ((delegate* unmanaged<nint, uint>)Slot(instance, ReleaseSlot))(instance);
        }
    }

    private static void NotNull(nint instance)
    {
        if (instance == 0)
        {
            throw new COMException("No object was returned.", NoObject);
        }
    }

    private static void Check(int result)
    {
        if (result < 0)
        {
            Marshal.ThrowExceptionForHR(result);
        }
    }
}
