using System.Collections.Generic;
using Rythmify.Core.Beatmap;
using Rythmify.Core.Replay;

namespace Rythmify.Core.Game;

public class JudgedInputRenderInfo {
	public int Lane;
	public float Y;
	public int DespawnYThreshold;
	public float SpawnTime;
	public JudgeType Judge;
	public string HitError;
}

public class JudgedInputPlayer {
	private ProcessedReplayResult _result;
	private BeatmapData _beatmap;
	private ScrollInfo _scrollInfo;
	private bool _isPlaying;
	private double _currentPlayTime;
	private int _spawnedJudgedInputs = 0;

	public List<JudgedInputRenderInfo> RenderedJudgedInputs { get; private set; }

	public JudgedInputPlayer(ProcessedReplayResult res, BeatmapData beatmap, int hitPosition) {
		_result = res;
		_beatmap = beatmap;
		_isPlaying = false;
		_currentPlayTime = -_beatmap.GeneralData.AudioLeadIn;
		RenderedJudgedInputs = new List<JudgedInputRenderInfo>();
		_spawnedJudgedInputs = 0;
		_scrollInfo = new(28, hitPosition, -100, beatmap.DominantBpm);
	}

	public bool AudioStarted => _currentPlayTime >= 0;

	public void Play() => _isPlaying = true;
	public void Pause() => _isPlaying = false;

	public void ScrollSpeedUp() => _scrollInfo.ScrollSpeedUp();
	public void ScrollSpeedDown() => _scrollInfo.ScrollSpeedDown();

	public void SetScrollSpeed(int scrollSpeed) {
		_scrollInfo.SetScrollSpeed(scrollSpeed);
	}

	public void Update(double deltaTime) {
		if (!_isPlaying) return;
		_currentPlayTime += deltaTime;

		HandleJudgeSpawn(deltaTime);
		HandleJudgeScroll();
		HandleJudgeDespawn();
	}

	public void Reset(ReplayData replayData) {
		_isPlaying = false;
		_currentPlayTime = replayData.StartDelay == -1 ? 0 : replayData.StartDelay;
		// _currentPlayTime = 0;
		RenderedJudgedInputs = new List<JudgedInputRenderInfo>();
		_spawnedJudgedInputs = 0;
	}

	public void HandleJudgeDespawn() {
		RenderedJudgedInputs.RemoveAll(judge => judge.Y > judge.DespawnYThreshold);
	}

	public void HandleJudgeScroll() {
		foreach (var judge in RenderedJudgedInputs)
			judge.Y = _scrollInfo.GetNoteY(judge.SpawnTime, _currentPlayTime, _beatmap.TimingPoints);
	}

	public void HandleJudgeSpawn(double deltaTime) {
		var previousPlayTime = _currentPlayTime - deltaTime;

		for (int i = _spawnedJudgedInputs; i < _result.JudgedInputs.Count; i++) {
			JudgedInput judge = _result.JudgedInputs[i];

			float judgeSpawnTime = _scrollInfo.GetNoteSpawnTime(judge.Timestamp, _beatmap.TimingPoints);
			if (_currentPlayTime < judgeSpawnTime)
				break;

			bool isCrossingJudgeTime = (judgeSpawnTime < 0 || previousPlayTime < judgeSpawnTime) && _currentPlayTime >= judgeSpawnTime;
			if (!isCrossingJudgeTime)
				continue;

				SpawnSimpleJudge(judge);
			_spawnedJudgedInputs++;
		}
	}

	public void SpawnSimpleJudge(JudgedInput judge) {
		RenderedJudgedInputs.Add(new JudgedInputRenderInfo {
			Lane = judge.Column,
			Y = int.MinValue,
			DespawnYThreshold = BaseDespawnThreshold,
			SpawnTime = _scrollInfo.GetNoteSpawnTime(judge.Timestamp, _beatmap.TimingPoints),
			Judge = judge.Judge,
			HitError = $"{judge.HitError}ms"
		});
	}

	public const int BaseDespawnThreshold = 550;
}
