using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UnbeatableCustomMode;

/// <summary>
/// Unattended in-game check (MelonPreferences <c>SmokeTest = true</c>, off by default).
/// Opens the arcade menu, starts the first song this mod converted from hwa/, watches it for
/// <see cref="ProbeSeconds"/> seconds and logs one <c>[SmokeTest] PASS</c> or <c>FAIL</c> line, then goes back
/// to the arcade menu the way the pause menu does, so the song never reaches the score screen.
/// The whole run is muted. tools/smoke/run.py flips the preference, waits for the line and closes the game.
///
/// ArcadeSongDatabase.PlaySong is deliberately not used: it writes the play count to the user's save.
/// Like the rest of the mod, game types are only reached by reflection (no Assembly-CSharp reference);
/// a renamed member ends the check with a FAIL line that names it.
/// </summary>
internal static class SmokeTest
{
    private enum Step { Boot, OpenMenu, Songs, Settle, Stage, Start, Playing, Leave, Done }

    private const float BootSeconds = 20f;
    private const float ScreenTimeoutSeconds = 60f;
    private const float SettleSeconds = 5f;
    private const float ProbeSeconds = 12f;
    private const float MinProgressMs = 9000f;
    private const BindingFlags AnyMember =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly object[] MasterBusNameArgs = { "bus:/" };
    private static readonly object[] ZeroVolumeArgs = { 0f };

    private static MelonLogger.Instance _log;
    private static Step _step;
    private static float _stepStart;
    private static Type _levelManager, _controllerType, _databaseType, _jeffBezosType;
    private static MethodInfo _getBus, _setVolume;
    private static bool _setVolumeLookupDone;
    private static bool _muted;
    private static object _controller;
    private static string _songPath, _chartFile;
    private static int _firstLeft;
    private static float _firstPosition;

    internal static bool Enabled { get; private set; }

    internal static void Begin(MelonLogger.Instance logger)
    {
        if (logger == null) return;
        _log = logger;
        Enabled = true;
        _stepStart = Time.realtimeSinceStartup;
        _setVolume = null;
        _setVolumeLookupDone = false;
        _muted = false;
        try
        {
            _getBus = Type.GetType("FMODUnity.RuntimeManager, FMODUnity", throwOnError: false)
                ?.GetMethod("GetBus", new[] { typeof(string) });
        }
        catch (Exception)
        {
            _getBus = null;
        }
        _log.Msg("[SmokeTest] Unattended check is on: the game stays muted and plays one converted song by itself. Set SmokeTest = false to play normally.");
    }

    /// <summary>Called from OnLateUpdate, after the game has written its own volume for this frame.</summary>
    internal static void Tick()
    {
        if (!Enabled) return;
        Mute();
        if (_step == Step.Done) return;
        try
        {
            Advance(Time.realtimeSinceStartup - _stepStart);
        }
        catch (Exception ex)
        {
            Exception cause = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            // Leaving is the last step: the verdict is already logged, so only report why the menu did not open.
            if (_step == Step.Leave)
            {
                _log.Warning($"[SmokeTest] Could not return to the arcade menu: {cause.Message}");
                Go(Step.Done);
            }
            else Finish(false, $"{_step}: {cause.GetType().Name}: {cause.Message}");
        }
    }

    private static void Advance(float elapsed)
    {
        switch (_step)
        {
            case Step.Boot:
                if (elapsed < BootSeconds) return;
                Application.runInBackground = true;
                _levelManager = Resolve("LevelManager", "LevelManager");
                _controllerType = Resolve("Rhythm.RhythmController", "RhythmController");
                _databaseType = Resolve("Arcade.UI.SongSelect.ArcadeSongDatabase", "ArcadeSongDatabase");
                if (!_muted) _log.Warning("[SmokeTest] Could not mute the game (FMOD master bus not reachable).");
                _log.Msg($"[SmokeTest] Scene {SceneManager.GetActiveScene().name} -> arcade menu");
                Go(Step.OpenMenu);
                return;

            case Step.OpenMenu:
                // LoadLevel refuses (returns false) while another transition is running, so keep asking.
                if (FindDatabase() != null || OpenArcadeMenu()) Go(Step.Songs);
                else FailAfter(elapsed, "the game never accepted the switch to the arcade menu");
                return;

            case Step.Songs:
                if (FindDatabase() is object database && Get(database, "SongDatabase") is IDictionary { Count: > 0 }) Go(Step.Settle);
                else FailAfter(elapsed, "the arcade song list did not load");
                return;

            case Step.Settle:
                if (elapsed >= SettleSeconds) StartSong();
                return;

            case Step.Stage:
                _controller = Object.FindFirstObjectByType(_controllerType);
                if (_controller is Object controllerObject && controllerObject != null) Go(Step.Start);
                else FailAfter(elapsed, $"the play scene did not open ({_songPath})");
                return;

            case Step.Start:
                Set(_controller, "noFailOverride", true);
                if (Is(_controller, "Playing") && Is(Get(_controller, "songTracker"), "Started"))
                {
                    _firstLeft = NotesLeft();
                    _firstPosition = Position();
                    Go(Step.Playing);
                }
                else FailAfter(elapsed, $"the song did not start ({_songPath})");
                return;

            case Step.Playing:
                if (elapsed >= ProbeSeconds) Judge();
                return;

            case Step.Leave:
                if (OpenArcadeMenu()) Go(Step.Done);
                else if (elapsed > ScreenTimeoutSeconds) throw new TimeoutException("the game never accepted the switch");
                return;
        }
    }

    private static void StartSong()
    {
        object database = FindDatabase();
        if (database == null)
        {
            Finish(false, "the arcade song database disappeared before starting the song");
            return;
        }

        // Only folders this mod converted carry .hwa-cache; other custom songs are not ours to judge.
        ICollection values = ((IDictionary)Get(database, "SongDatabase")).Values;
        int customCount = 0;
        int mineCount = 0;
        object firstMine = null;
        foreach (object item in values)
        {
            if (item == null || !Is(item, "CustomSong")) continue;
            customCount++;
            if (HasModCache(item))
            {
                mineCount++;
                firstMine ??= item;
            }
        }
        _log.Msg($"[SmokeTest] {values.Count} charts listed, {customCount} custom, {mineCount} converted by this mod");
        if (firstMine == null)
        {
            Finish(false, "no converted song in the song list (is there a song folder in hwa/?)");
            return;
        }

        object info = Get(firstMine, "BeatmapInfo");
        _songPath = (string)Get(firstMine, "Path");
        _chartFile = Path.GetFileName((string)Get(info, "FilePath"));
        Go(Step.Stage);
        Call(_levelManager, "LoadCustomArcadeLevel", Get(firstMine, "Song"), Get(info, "difficulty"));
    }

    private static bool HasModCache(object item)
    {
        string customPath = Get(Get(item, "Song"), "CustomPath") as string;
        if (string.IsNullOrWhiteSpace(customPath)) return false;
        try
        {
            return File.Exists(Path.Combine(customPath, HwaCacheStore.CacheFileName));
        }
        catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
        {
            return false;
        }
    }

    private static void Judge()
    {
        if (_controller is not Object controllerObject || controllerObject == null)
        {
            Finish(false, $"{_songPath} ({_chartFile}): RhythmController was destroyed before judgement");
            return;
        }

        int total = ((ICollection)Get(Get(_controller, "beatmap"), "notes")).Count, left = NotesLeft();
        float position = Position();
        bool playing = Is(_controller, "Playing");
        Finish(playing && total > 0 && position - _firstPosition > MinProgressMs && left < _firstLeft,
            $"{_songPath} ({_chartFile}) in {SceneManager.GetActiveScene().name}: {_firstPosition:F0} -> {position:F0} ms, {total} notes, {_firstLeft} -> {left} left to spawn, audio playing {Is(Get(_controller, "songTracker"), "Playing")}");
    }

    /// <summary>Logs the verdict. Once a song was opened it is also left, so it cannot run on to the score screen.</summary>
    private static void Finish(bool ok, string detail)
    {
        string line = $"[SmokeTest] {(ok ? "PASS" : "FAIL")} - {detail}";
        if (ok) _log.Msg(line);
        else _log.Error(line);
        Go(_step >= Step.Stage ? Step.Leave : Step.Done);
    }

    private static void FailAfter(float elapsed, string why)
    {
        if (elapsed > ScreenTimeoutSeconds) Finish(false, why);
    }

    private static void Go(Step step)
    {
        _step = step;
        _stepStart = Time.realtimeSinceStartup;
    }

    private static void Mute()
    {
        if (_getBus == null) return;
        try
        {
            object bus = _getBus.Invoke(null, MasterBusNameArgs);
            if (bus == null) return;
            if (!_setVolumeLookupDone)
            {
                _setVolume = bus.GetType().GetMethod("setVolume", new[] { typeof(float) });
                _setVolumeLookupDone = true;
            }
            if (_setVolume == null) return;
            _setVolume.Invoke(bus, ZeroVolumeArgs);
            _muted = true;
        }
        catch (Exception)
        {
            // FMOD banks are not loaded yet during the first seconds.
        }
    }

    private static object FindDatabase() => Get(_databaseType, "Instance") is Object database && database != null ? database : null;

    private static bool OpenArcadeMenu() =>
        Call(_levelManager, "LoadLevel", Get(_jeffBezosType ??= Resolve("JeffBezosController", "JeffBezosController"), "arcadeMenuScene")) is true;

    private static int NotesLeft() => ((ICollection)Get(_controller, "notes")).Count;

    private static float Position() => (float)Get(Get(_controller, "songTracker"), "Position");

    private static bool Is(object owner, string name) => Get(owner, name) is true;

    private static Type Resolve(string fullName, string simpleName) =>
        UnbeatableModEntry.ResolveGameType(fullName, simpleName) ?? throw new TypeLoadException($"{simpleName} not found in the game");

    /// <summary>Reads a field or property; pass a Type as the owner for static members.</summary>
    private static object Get(object owner, string name)
    {
        if (owner == null) throw new ArgumentNullException(nameof(owner), $"Cannot read member '{name}' from null.");
        Type type = owner as Type ?? owner.GetType();
        object target = owner is Type ? null : owner;
        FieldInfo field = UnbeatableModEntry.ResolveField(type, name, AnyMember);
        if (field != null) return field.GetValue(target);
        PropertyInfo property = UnbeatableModEntry.ResolveProperty(type, name, AnyMember);
        if (property != null) return property.GetValue(target);
        throw new MissingMemberException(type.FullName, name);
    }

    private static void Set(object owner, string name, object value)
    {
        FieldInfo field = UnbeatableModEntry.ResolveField(owner.GetType(), name, AnyMember) ?? throw new MissingMemberException(owner.GetType().FullName, name);
        field.SetValue(owner, value);
    }

    /// <summary>Calls the static overload whose first parameters accept <paramref name="args"/>; the rest must be optional.</summary>
    private static object Call(Type type, string name, params object[] args)
    {
        foreach (MethodInfo method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (method.Name != name) continue;
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length < args.Length) continue;
            if (!args.Select((arg, i) => parameters[i].ParameterType.IsInstanceOfType(arg)).All(fits => fits)) continue;
            if (!parameters.Skip(args.Length).All(parameter => parameter.HasDefaultValue)) continue;
            return method.Invoke(null, args.Concat(parameters.Skip(args.Length).Select(parameter => parameter.DefaultValue)).ToArray());
        }
        throw new MissingMethodException(type.FullName, name);
    }
}
