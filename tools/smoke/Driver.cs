// 무인 실기 점검용 도우미. 아케이드 메뉴를 열고, hwa 에서 변환된 곡을 무음·노 페일로 플레이해
// 노트가 실제로 나오는지 본다. 결과는 [smoke] PASS/FAIL 한 줄.
// ArcadeSongDatabase.PlaySong 은 사용자의 플레이 통계를 저장하므로 쓰지 않는다.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Arcade.UI.SongSelect;
using FMODUnity;
using MelonLoader;
using Rhythm;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: MelonInfo(typeof(SmokeDriver), "smoke-play", "1.0.0", "hwa")]

public sealed class SmokeDriver : MelonMod
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly FieldInfo Notes = typeof(RhythmController).GetField("notes", Any);
    RhythmController _play;

    public override void OnInitializeMelon() => MelonCoroutines.Start(Run());

    // 게임이 매 프레임 음량을 되돌리므로 여기서도 매 프레임 0 으로 둔다.
    public override void OnLateUpdate()
    {
        try { RuntimeManager.GetBus("bus:/").setVolume(0f); } catch { }
        if (_play != null) _play.noFailOverride = true;
    }

    static int Left(RhythmController c) => (Notes?.GetValue(c) as ICollection)?.Count ?? -1;
    void End(bool ok, string why) => LoggerInstance.Msg($"[smoke] {(ok ? "PASS" : "FAIL")} — {why}");

    IEnumerator Run()
    {
        yield return new WaitForSecondsRealtime(20f);
        LoggerInstance.Msg($"[smoke] 장면 {SceneManager.GetActiveScene().name} → 아케이드 메뉴");
        if (ArcadeSongDatabase.Instance == null) LevelManager.LoadLevel(JeffBezosController.arcadeMenuScene);
        float end = Time.realtimeSinceStartup + 60f;
        while ((ArcadeSongDatabase.Instance == null || ArcadeSongDatabase.Instance.SongDatabase.Count == 0) && Time.realtimeSinceStartup < end) yield return null;
        var db = ArcadeSongDatabase.Instance;
        if (db == null) { End(false, "아케이드 곡 목록이 뜨지 않음"); yield break; }
        yield return new WaitForSecondsRealtime(5f);

        // .hwa-cache 가 있는 폴더가 이 모드가 변환한 곡이다.
        List<ArcadeSongDatabase.BeatmapItem> mine = db.SongDatabase.Values.Where(i => i.CustomSong && File.Exists(Path.Combine(i.Song.CustomPath, ".hwa-cache"))).ToList();
        LoggerInstance.Msg($"[smoke] 곡 목록 {db.SongDatabase.Count}개 중 커스텀 {db.SongDatabase.Values.Count(i => i.CustomSong)}개, 이 모드가 변환한 채보 {mine.Count}개");
        var item = mine.FirstOrDefault();
        if (item == null) { End(false, "변환된 곡이 곡 목록에 없음"); yield break; }
        string file = ((CustomBeatmapInfo)item.BeatmapInfo).FilePath;
        LevelManager.LoadCustomArcadeLevel(item.Song, item.BeatmapInfo.difficulty);

        end = Time.realtimeSinceStartup + 60f;
        while (_play == null && Time.realtimeSinceStartup < end) { _play = UnityEngine.Object.FindFirstObjectByType<RhythmController>(); yield return null; }
        if (_play == null) { End(false, $"플레이 장면이 열리지 않음({item.Path})"); yield break; }
        while (!(_play.Playing && _play.songTracker.Started) && Time.realtimeSinceStartup < end) yield return null;
        int total = _play.beatmap.notes.Count, first = Left(_play);
        float t0 = _play.songTracker.Position;
        yield return new WaitForSecondsRealtime(12f);
        float t1 = _play.songTracker.Position;
        int left = Left(_play);
        End(_play.Playing && total > 0 && t1 - t0 > 9000f && left < first,
            $"{item.Path} ({Path.GetFileName(file)}) 장면 {SceneManager.GetActiveScene().name}, 진행 {t0:F0}→{t1:F0}ms, 채보 노트 {total}개, 남은 노트 {first}→{left}, 재생 중 {_play.songTracker.Playing}");
    }
}
