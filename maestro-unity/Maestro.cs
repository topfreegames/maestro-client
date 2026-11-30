using System;
using System.Threading;
using System.Runtime.InteropServices;
#if MAESTRO_DOTNET
using Debug = MaestroDotnetLog;
#else
using UnityEngine;
using AOT;
#endif

public class MaestroClient {
  public static bool AutoPingEnable = true;

  public enum Status {
    Ready,
    Occupied,
    Terminating,
    Terminated,
  }

  public enum Event {
    Join,
    Left
  }

#if MAESTRO_DOTNET
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
#else
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]
#endif
    private delegate void DebugLog(string log);
#if MAESTRO_DOTNET
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
#else
  [UnmanagedFunctionPointer(CallingConvention.StdCall)]
#endif
    public delegate void OnTerminating();

  private static readonly DebugLog debugLog = DebugWrapper;
  private static readonly IntPtr functionPointer = Marshal.GetFunctionPointerForDelegate(debugLog);
  private static IntPtr maestroClient = IntPtr.Zero;
  private static string Metadata = "{}";
#if MAESTRO_DOTNET
  private static readonly object InitializationLock = new object();
  private static volatile bool initialized;
#else
  private static float PingInterval = 30;
  private static bool initialized = false;
  private delegate void DebugWrapperDelegate(string log);

  // Static callback storage for IL2CPP compatibility
  private static OnTerminating userOnTerminatingCallback = null;
  private static readonly OnTerminating onTerminatingWrapper = OnTerminatingStaticWrapper;
  private static readonly IntPtr onTerminatingFunctionPointer = Marshal.GetFunctionPointerForDelegate(onTerminatingWrapper);
#endif

#if !MAESTRO_DOTNET
  [MonoPInvokeCallback(typeof(DebugWrapperDelegate))]
#endif
  private static void DebugWrapper(string log) {
#if DEBUG
    Debug.Log("Maestro:" + log);
#endif
  }

#if !MAESTRO_DOTNET
  /// <summary>
  /// Static wrapper for OnTerminating callback - required for IL2CPP compatibility.
  /// IL2CPP cannot marshal instance methods or lambdas to native code.
  /// </summary>
  [MonoPInvokeCallback(typeof(OnTerminating))]
  private static void OnTerminatingStaticWrapper() {
    if (userOnTerminatingCallback != null) {
      userOnTerminatingCallback();
    }
  }
#endif

  public static string Address {
    get {
      if (!IsInitialized) return null;

      IntPtr ptr = GetAddressInternal(maestroClient);
      return ReadNativeString(ptr);
    }
  }

  private static string ReadNativeString(IntPtr pointer) {
#if MAESTRO_DOTNET
    try {
      return Marshal.PtrToStringAuto(pointer);
    } finally {
      FreeNativeString(pointer);
    }
#else
    return Marshal.PtrToStringAuto(pointer);
#endif
  }

  private static bool IsInitialized {
    get {
      if (!initialized) {
        Debug.LogError("Maestro: calling methods before initialization!");
      }
      return initialized;
    }
  }

  public static void Initialize(string apiUrl, string scheduler = null, string id = null, bool autoPing = true, float pingInterval = 30.0f, OnTerminating onTerminatingFunction = null, string metadata = "{}") {
#if MAESTRO_DOTNET
    if (onTerminatingFunction != null)
      throw new NotSupportedException("Configure termination through the .NET host's shutdown lifecycle.");

    lock (InitializationLock) {
      if (initialized) return;

      if (!Uri.TryCreate(apiUrl, UriKind.Absolute, out var api) || (api.Scheme != Uri.UriSchemeHttp && api.Scheme != Uri.UriSchemeHttps))
        throw new ArgumentException("A Maestro HTTP or HTTPS endpoint is required.", nameof(apiUrl));

      if (autoPing && !(pingInterval >= 0.001f && (double)pingInterval * 1000 <= int.MaxValue))
        throw new ArgumentOutOfRangeException(nameof(pingInterval), "The auto-ping interval must be a positive duration supported by Thread.Sleep.");

      if (scheduler == null && id == null) {
        scheduler = Environment.GetEnvironmentVariable("MAESTRO_SCHEDULER_NAME");
        id = Environment.GetEnvironmentVariable("MAESTRO_ROOM_ID");
      }

      if (string.IsNullOrWhiteSpace(scheduler) || string.IsNullOrWhiteSpace(id))
        throw new InvalidOperationException("Provide both the Maestro scheduler and room ID or set MAESTRO_SCHEDULER_NAME and MAESTRO_ROOM_ID.");

      LinkDebugInternal(functionPointer);
      maestroClient = ClientInternal(apiUrl, 0);
      if (!InitializeInternal(maestroClient, scheduler, id))
        throw new InvalidOperationException("Maestro client failed to initialize.");

      Metadata = metadata ?? "{}";
      AutoPingEnable = autoPing;
      initialized = true;
      Debug.Log("Maestro client initialized successfully");

      if (autoPing) {
        var interval = TimeSpan.FromMilliseconds(Math.Ceiling((double)pingInterval * 1000));
        var thread = new Thread(() => AutopingFunction(interval)) { IsBackground = true };
        thread.Start();
      }
    }
#else
    if (!initialized) {
      LinkDebugInternal (functionPointer);
      if (onTerminatingFunction != null) {
        // Store user callback and use static wrapper for IL2CPP compatibility
        userOnTerminatingCallback = onTerminatingFunction;
        LinkOnTerminatingInternal (onTerminatingFunctionPointer);
      }
      maestroClient = ClientInternal (apiUrl, 0);

      var initilized = false;

      if (string.IsNullOrEmpty (scheduler) || string.IsNullOrEmpty (id)) {
        initilized = InitializeInternal (maestroClient);
      } else {
        initilized = InitializeInternal (maestroClient, scheduler, id);
      }

      if (initilized) {
        Debug.Log ("Maestro client initialized successfully");
      } else {
        Debug.LogError ("Maestro client failed to initialize 😿 : " + apiUrl);
      }

      Metadata = metadata;
      AutoPingEnable = autoPing;
      PingInterval = pingInterval;
      var thread = new Thread(AutopingFunction);
      thread.Start();

      initialized = true;
    }
#endif
  }

#if MAESTRO_DOTNET
  private static void AutopingFunction(TimeSpan interval) {
    while (Volatile.Read(ref AutoPingEnable)) {
      Thread.Sleep(interval);
      if (Volatile.Read(ref AutoPingEnable)) Ping();
    }
  }
#else
  private static void AutopingFunction()
  {
    while (AutoPingEnable)
    {
      Thread.Sleep((int)PingInterval * 1000);
      Ping();
    }
  }
#endif

  public static void Ping() {
    if (!IsInitialized) return;
    PingInternal(maestroClient, Metadata);
  }

  public static void Ping(string metadata) {
    if (!IsInitialized) return;
    PingInternal(maestroClient, metadata);
  }

#if MAESTRO_DOTNET
  /// <summary>Sends the supplied state in a single ping and returns the rooms API acknowledgement.</summary>
  public static bool TryPing(Status status, int runningMatches, string metadata = null) {
    if (!IsInitialized) return false;
    if (runningMatches < 0) throw new ArgumentOutOfRangeException(nameof(runningMatches));

    string wireStatus;
    switch (status) {
      case Status.Ready: wireStatus = "ready"; break;
      case Status.Occupied: wireStatus = "occupied"; break;
      case Status.Terminating: wireStatus = "terminating"; break;
      case Status.Terminated: wireStatus = "terminated"; break;
      default: throw new ArgumentOutOfRangeException(nameof(status));
    }

    return PingWithStatusInternal(maestroClient, wireStatus, runningMatches, metadata ?? Metadata);
  }
#endif

  public static string PlayerEvent(Event playerEvent) {
    if (!IsInitialized) return "";
    IntPtr ptr;
    switch (playerEvent) {
      case Event.Join:
        ptr = PlayerJoinInternal (maestroClient);
        return ReadNativeString(ptr);
      case Event.Left:
        ptr = PlayerLeftInternal (maestroClient);
        return ReadNativeString(ptr);
      default:
        return "";
    }
  }

  public static string PlayerEvent(Event playerEvent, string metadata) {
    if (!IsInitialized) return "";
    IntPtr ptr;
    switch (playerEvent) {
      case Event.Join:
        ptr = PlayerJoinInternal (maestroClient, metadata);
        return ReadNativeString(ptr);
      case Event.Left:
        ptr = PlayerLeftInternal (maestroClient, metadata);
        return ReadNativeString(ptr);
      default:
        return "";
    }
  }

  public static string RoomEvent(string roomEvent) {
    if (!IsInitialized) return "";
    IntPtr ptr;
    ptr = RoomEventInternal (maestroClient, roomEvent);
    return ReadNativeString(ptr);
  }

  public static string RoomEvent(string roomEvent, string metadata) {
    if (!IsInitialized) return "";
    IntPtr ptr;
    ptr = RoomEventInternal (maestroClient, roomEvent, metadata);
    return ReadNativeString(ptr);
  }

  public static void UpdateStatus(Status status) {
    if (!IsInitialized) return;

    switch (status) {
      case Status.Ready:
        RoomReadyInternal(maestroClient);
        break;
      case Status.Occupied:
        RoomOccupiedInternal(maestroClient);
        break;
      case Status.Terminating:
        RoomTerminatingInternal(maestroClient);
        break;
      case Status.Terminated:
        RoomTerminatedInternal(maestroClient);
        break;
    }
  }

  public static void UpdateStatus(Status status, string metadata) {
    if (!IsInitialized) return;

    switch (status) {
      case Status.Ready:
        RoomReadyInternal(maestroClient,metadata);
        break;
      case Status.Occupied:
        RoomOccupiedInternal(maestroClient,metadata);
        break;
      case Status.Terminating:
        RoomTerminatingInternal(maestroClient,metadata);
        break;
      case Status.Terminated:
        RoomTerminatedInternal(maestroClient,metadata);
        break;
    }
  }

  public static void SetRunningMatches(int runningMatches) {
    if (!IsInitialized) return;

    SetRunningMatchesInternal(maestroClient, runningMatches);
  }

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_get_address")]
    private static extern IntPtr GetAddressInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_get_ping_interval")]
    private static extern int GetPingIntervalInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_initialize")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool InitializeInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_initialize_with_scheduler_and_id")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool InitializeInternal(IntPtr obj, string scheduler, string id);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "set_debug")]
#if MAESTRO_DOTNET
    private static extern void LinkDebugInternal(IntPtr debugCal);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_free_string")]
    private static extern void FreeNativeString(IntPtr pointer);
#else
    private static extern void LinkDebugInternal([MarshalAs(UnmanagedType.FunctionPtr)] IntPtr debugCal);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "set_on_terminating")]
    private static extern void LinkOnTerminatingInternal([MarshalAs(UnmanagedType.FunctionPtr)] IntPtr onTerminatingCal);
#endif

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_create_client_with_ping_interval")]
    private static extern IntPtr ClientInternal(string maestroApiUrl, int pingInterval);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_ping")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool PingInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_ping_with_metadata")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool PingInternal(IntPtr obj, string metadata);

#if MAESTRO_DOTNET
  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_ping_with_status")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool PingWithStatusInternal(IntPtr obj, string status, int runningMatches, string metadata);
#endif

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_occupied")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomOccupiedInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_ready")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomReadyInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminated")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomTerminatedInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminating")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomTerminatingInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_occupied_with_metadata")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomOccupiedInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_ready_with_metadata")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomReadyInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminated_with_metadata")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomTerminatedInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminating_with_metadata")]
#if MAESTRO_DOTNET
  [return: MarshalAs(UnmanagedType.I1)]
#endif
    private static extern bool RoomTerminatingInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_set_ping_interval")]
    private static extern void SetPingIntervalInternal(IntPtr obj, int pingInterval);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_set_running_matches")]
    private static extern void SetRunningMatchesInternal(IntPtr obj, int runningMatches);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_player_join_with_metadata")]
    private static extern IntPtr PlayerJoinInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_player_left_with_metadata")]
    private static extern IntPtr PlayerLeftInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_player_join")]
    private static extern IntPtr PlayerJoinInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_player_left")]
    private static extern IntPtr PlayerLeftInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_event_with_metadata")]
    private static extern IntPtr RoomEventInternal(IntPtr obj, string roomEvent, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_event")]
    private static extern IntPtr RoomEventInternal(IntPtr obj, string roomEvent);
}
