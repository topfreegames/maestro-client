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

  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DebugLog(string log);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void OnTerminating();

  private static readonly DebugLog debugLog = DebugWrapper;
  private static readonly IntPtr functionPointer = Marshal.GetFunctionPointerForDelegate(debugLog);
  private static IntPtr maestroClient = IntPtr.Zero;
  private static float PingInterval = 30;
  private static bool initialized = false;
  private static string Metadata = "{}";
#if !MAESTRO_DOTNET
  private delegate void DebugWrapperDelegate(string log);
#endif

  // Static callback storage for IL2CPP compatibility
  private static OnTerminating userOnTerminatingCallback = null;
  private static readonly OnTerminating onTerminatingWrapper = OnTerminatingStaticWrapper;
  private static readonly IntPtr onTerminatingFunctionPointer = Marshal.GetFunctionPointerForDelegate(onTerminatingWrapper);

#if !MAESTRO_DOTNET
  [MonoPInvokeCallback(typeof(DebugWrapperDelegate))]
#endif
  private static void DebugWrapper(string log) {
#if DEBUG
    Debug.Log("Maestro:" + log);
#endif
  }

  /// <summary>
  /// Static wrapper for OnTerminating callback - required for IL2CPP compatibility.
  /// IL2CPP cannot marshal instance methods or lambdas to native code.
  /// </summary>
#if !MAESTRO_DOTNET
  [MonoPInvokeCallback(typeof(OnTerminating))]
#endif
  private static void OnTerminatingStaticWrapper() {
    if (userOnTerminatingCallback != null) {
      userOnTerminatingCallback();
    }
  }

  public static string Address {
    get {
      if (!IsInitialized) return null;

      IntPtr ptr = GetAddressInternal(maestroClient);
      return Marshal.PtrToStringAuto(ptr);
    }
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
#if MAESTRO_DOTNET
      thread.IsBackground = true;
#endif
      thread.Start();

      initialized = true;
    }
  }

  private static void AutopingFunction()
  {
    while (AutoPingEnable)
    {
      Thread.Sleep((int)PingInterval * 1000);
      Ping();
    }
  }

  public static void Ping() {
    if (!IsInitialized) return;
    PingInternal(maestroClient, Metadata);
  }

  public static void Ping(string metadata) {
    if (!IsInitialized) return;
    PingInternal(maestroClient, metadata);
  }

  public static string PlayerEvent(Event playerEvent) {
    if (!IsInitialized) return "";
    IntPtr ptr;
    switch (playerEvent) {
      case Event.Join:
        ptr = PlayerJoinInternal (maestroClient);
        return Marshal.PtrToStringAuto(ptr);
      case Event.Left:
        ptr = PlayerLeftInternal (maestroClient);
        return Marshal.PtrToStringAuto(ptr);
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
        return Marshal.PtrToStringAuto(ptr);
      case Event.Left:
        ptr = PlayerLeftInternal (maestroClient, metadata);
        return Marshal.PtrToStringAuto(ptr);
      default:
        return "";
    }
  }

  public static string RoomEvent(string roomEvent) {
    if (!IsInitialized) return "";
    IntPtr ptr;
    ptr = RoomEventInternal (maestroClient, roomEvent);
    return Marshal.PtrToStringAuto(ptr);
  }

  public static string RoomEvent(string roomEvent, string metadata) {
    if (!IsInitialized) return "";
    IntPtr ptr;
    ptr = RoomEventInternal (maestroClient, roomEvent, metadata);
    return Marshal.PtrToStringAuto(ptr);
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
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool InitializeInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_initialize_with_scheduler_and_id")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool InitializeInternal(IntPtr obj, string scheduler, string id);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "set_debug")]
    private static extern void LinkDebugInternal(IntPtr debugCal);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "set_on_terminating")]
    private static extern void LinkOnTerminatingInternal(IntPtr onTerminatingCal);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_create_client_with_ping_interval")]
    private static extern IntPtr ClientInternal(string maestroApiUrl, int pingInterval);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_ping")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool PingInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_ping_with_metadata")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool PingInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_occupied")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RoomOccupiedInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_ready")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RoomReadyInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminated")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RoomTerminatedInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminating")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RoomTerminatingInternal(IntPtr obj);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_occupied_with_metadata")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RoomOccupiedInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_ready_with_metadata")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RoomReadyInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminated_with_metadata")]
  [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool RoomTerminatedInternal(IntPtr obj, string metadata);

  [DllImport("libmaestro", CallingConvention = CallingConvention.Cdecl, EntryPoint = "internal_room_terminating_with_metadata")]
  [return: MarshalAs(UnmanagedType.I1)]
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
