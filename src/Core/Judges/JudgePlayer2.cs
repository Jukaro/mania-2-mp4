using System.Collections.Generic;
using Rythmify.Core.Replay;

namespace Rythmify.Core.Judges;

public class JudgePlayer2 {
	private ProcessedReplayResult _result;
	public double CurrentPlayTime;
	public int CurrentInputIndex;
	public bool IsPlaying { get; private set; }
	private ReplayData _replay;
	private int _columnCount;

	Dictionary<JudgeType, string> _judgeToScore = new() {
		{ JudgeType.Perfect, "300g" },
		{ JudgeType.Great, "300" },
		{ JudgeType.Good, "200" },
		{ JudgeType.Ok, "100" },
		{ JudgeType.Meh, "50" },
		{ JudgeType.Miss, "Miss" },
		{ JudgeType.NoInputMiss, "NoInputMiss" },
	};

	private Dictionary<JudgeType, short> _judgeCountByType = new () {
		{ JudgeType.Perfect, 0 },
		{ JudgeType.Great, 0 },
		{ JudgeType.Good, 0 },
		{ JudgeType.Ok, 0 },
		{ JudgeType.Meh, 0 },
		{ JudgeType.Miss, 0 },
		{ JudgeType.NoInputMiss, 0 },
	};

	public JudgePlayer2(ProcessedReplayResult res, ReplayData replay) {
		Init(res, replay);
	}

	public void Init(ProcessedReplayResult res, ReplayData replay) {
		_result = res;
		CurrentInputIndex = 0;
		_replay = replay;
		_columnCount = _replay.LaneCount;
		// CurrentPlayTime = startDelay - audioLeadIn;
		CurrentPlayTime = 0;
		IsPlaying = false;
	}

	public void Play() => IsPlaying = true;
	public void Pause() => IsPlaying = false;

	public void Update(double deltaTime) {
		if (!IsPlaying || CurrentInputIndex >= _result.JudgedInputs.Count) return;

		CurrentPlayTime += deltaTime;

		while (CurrentInputIndex < _result.JudgedInputs.Count && CurrentPlayTime > _result.JudgedInputs[CurrentInputIndex].Timestamp) {
			var JudgedInput = _result.JudgedInputs[CurrentInputIndex];
			_judgeCountByType[JudgedInput.Judge]++;
			var replay = CreateReplayFromJudgeCount(_columnCount);
			var v1Accuracy = ScoreMetrics.ComputeV1Accuracy(replay);
			var v2Accuracy = ScoreMetrics.ComputeV2Accuracy(replay);
			Logger.LogDebug($"{_judgeToScore[JudgedInput.Judge]} (v1: {v1Accuracy:F2}%) ((false) v2: {v2Accuracy:F2}%) ({JudgedInput.Timestamp})");
			CurrentInputIndex++;
		}
	}

	private ReplayData CreateReplayFromJudgeCount(int columnCount) {
			return new ReplayData(columnCount) {
				NbMax300s = _judgeCountByType[JudgeType.Perfect],
				Nb300s = _judgeCountByType[JudgeType.Great],
				Nb200s = _judgeCountByType[JudgeType.Good],
				Nb100s = _judgeCountByType[JudgeType.Ok],
				Nb50s = _judgeCountByType[JudgeType.Meh],
				NbMiss = (short)(_judgeCountByType[JudgeType.Miss] + _judgeCountByType[JudgeType.NoInputMiss])
			};
		}
}
