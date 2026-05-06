using System;
using System.Collections.Generic;
using System.Linq;
using Rythmify.Core.Beatmap;
using Rythmify.Core.Replay;
using SoundFlow.Structs;

namespace Rythmify.Core.Judges;

public enum ReplayNoteEventKind {
	Note,
	HoldNoteStart,
	HoldNoteEnd
}

public enum ReplayInputEventKind {
	Press,
	Release
}

// enum JudgeType {
// 	Perfect,
// 	Great,
// 	Good,
// 	Ok,
// 	Meh,
// 	Miss,
// 	Ghost,
// 	NoInputMiss
// }

enum JudgeType {
	NoInputMiss,
	Ghost,
	Miss,
	Meh,
	Ok,
	Good,
	Great,
	Perfect
}

enum ReplayEventCasesType {
	ValidPress,
	ValidRelease,
	Ignored
}

class ReplayEvent : IComparable<ReplayEvent> {
	public int Time;
	public int Column;

	public ReplayEvent() {
		Time = int.MaxValue;
		Column = -1;
	}

	public ReplayEvent(int time, int column) {
		Time = time;
		Column = column;
	}

	public int CompareTo(ReplayEvent rhs) {
		if (Time < rhs.Time) return -1;
		if (Time > rhs.Time) return 1;
		return 0;
	}
}

class ReplayNoteEvent : ReplayEvent {
	public ReplayNoteEventKind Kind;

	public ReplayNoteEvent(int time, ReplayNoteEventKind kind, int column) : base(time, column) {
		Kind = kind;
	}
}

class ReplayInputEvent : ReplayEvent {
	public ReplayInputEventKind Kind;

	public ReplayInputEvent(int time, ReplayInputEventKind kind, int column) : base(time, column) {
		Kind = kind;
	}
}

class ReplayJudgmentInfo {
	public ReplayEvent NextEvent;
	public ReplayEvent AttachedEvent;
	public ReplayNoteEvent Note;
	public ReplayInputEvent Input;

	public ReplayJudgmentInfo(ReplayEvent nextEvent, ReplayEvent attachedEvent, ReplayNoteEvent note, ReplayInputEvent input) {
		NextEvent = nextEvent;
		AttachedEvent = attachedEvent;
		Note = note;
		Input = input;
	}

	public ReplayJudgmentInfo(ReplayEvent closestNextNote, ReplayEvent closestNextInput, Dictionary<int, List<ReplayEvent>> nextNotes, Dictionary<int, List<ReplayEvent>> nextInputs) {
		bool isNextEventNote = closestNextNote.Time < closestNextInput.Time;

		NextEvent = isNextEventNote ? closestNextNote : closestNextInput;
		AttachedEvent = (isNextEventNote ? nextInputs : nextNotes)[NextEvent.Column].FirstOrDefault();
		Input = isNextEventNote ? (ReplayInputEvent)AttachedEvent : (ReplayInputEvent)NextEvent;
		Note = isNextEventNote ? (ReplayNoteEvent)NextEvent : (ReplayNoteEvent)AttachedEvent;
	}
}

public class JudgePlayer {


	public JudgePlayer(BeatmapWithScores beatmap, ReplayData replay, int inputOffset) {
		var inputs = replay.Inputs;
		var notes = beatmap.Beatmap.HitObjects;
		var columnCount = (int)beatmap.BeatmapDBInfo.CircleSize;
		var audioLeadIn = beatmap.Beatmap.GeneralData.AudioLeadIn;
		var OD = beatmap.BeatmapDBInfo.OverallDifficulty;

		Dictionary<JudgeType, double> judgeWindows = new () {
			{ JudgeType.Perfect, 16 + 0.5 },
			{ JudgeType.Great, Math.Floor(64 - 3 * OD) + 0.5 },
			{ JudgeType.Good, Math.Floor(97 - 3 * OD) + 0.5 },
			{ JudgeType.Ok, Math.Floor(127 - 3 * OD) + 0.5 },
			{ JudgeType.Meh, Math.Floor(151 - 3 * OD) + 0.5 },
			{ JudgeType.Miss, Math.Floor(188 - 3 * OD) + 0.5 }
		};

		Logger.LogDebug($"audioLeadIn: {audioLeadIn}, replayStartDelay: {replay.StartDelay}, OD: {OD}, inputOffset: {inputOffset}");

		foreach (var entry in judgeWindows)
			Logger.LogDebug($"{entry.Key}: {entry.Value}");

		Logger.LogDebug("\n --- --- \n");

		Dictionary<JudgeType, string> judgeToScore = new () {
			{ JudgeType.Perfect, "300g" },
			{ JudgeType.Great, "300" },
			{ JudgeType.Good, "200" },
			{ JudgeType.Ok, "100" },
			{ JudgeType.Meh, "50" },
			{ JudgeType.Miss, "Miss" },
		};

		Dictionary<int, List<ReplayEvent>> nextNotes = new();
		Dictionary<int, List<ReplayEvent>> nextInputs = new();


		InitNextNotes(nextNotes, notes, columnCount, audioLeadIn);
		InitNextInputs(nextInputs, inputs, columnCount, replay, inputOffset);

		Dictionary<string, short> judgeCount = new () {
			{ "300g", 0 },
			{ "300", 0 },
			{ "200", 0 },
			{ "100", 0 },
			{ "50", 0 },
			{ "Miss", 0 },
		};

		int totalJudgeCount = 0;
		bool isAnyNoteLeft = true;

		int[] holdNoteStartStorage = new int[columnCount];

		for (int i = 0; isAnyNoteLeft; i++) {
			var closestNextNote = nextNotes.Min(n => n.Value.FirstOrDefault());
			var closestNextInput = nextInputs.Min(n => n.Value.FirstOrDefault());

			ReplayJudgmentInfo judgementInfo = new (closestNextNote, closestNextInput, nextNotes, nextInputs);
			ReplayNoteEvent note = judgementInfo.Note;
			ReplayInputEvent input = judgementInfo.Input;
			ReplayEvent closestNextReplayEvent = judgementInfo.NextEvent;
			ReplayEvent attachedReplayEvent = judgementInfo.AttachedEvent;

			Type nextEventType = closestNextReplayEvent.GetType();

			if (nextEventType == typeof(ReplayInputEvent) && nextNotes[closestNextInput.Column].Count == 0) {
				nextInputs[closestNextReplayEvent.Column].Remove(closestNextReplayEvent);
				continue;
			}

			int hitError = input.Time - note.Time;
			JudgeType judge = GetJudgeFromHitError(hitError, judgeWindows);
			ReplayEventCasesType replayEventCase = GetReplayEventCaseType(input, note);

			if (nextEventType == typeof(ReplayInputEvent))
				nextInputs[closestNextReplayEvent.Column].Remove(closestNextReplayEvent);
			else
				nextNotes[closestNextReplayEvent.Column].Remove(closestNextReplayEvent);

			if (replayEventCase == ReplayEventCasesType.Ignored || judge == JudgeType.Ghost || judge == JudgeType.NoInputMiss) {
				string status = replayEventCase == ReplayEventCasesType.Ignored ? replayEventCase.ToString() : judge.ToString();
				// Logger.LogDebug($"{closestNextReplayEvent.Time}: [{closestNextReplayEvent.Column}] {input.Kind} | {note.Kind} ({status})");
				continue;
			}

			if (note.Kind == ReplayNoteEventKind.HoldNoteStart) {
				holdNoteStartStorage[note.Column] = hitError;
				continue;
			} else if (note.Kind == ReplayNoteEventKind.HoldNoteEnd) {
				judge = GetLNJudgeFromHitError(holdNoteStartStorage[note.Column], hitError, judgeWindows);
			}

			judgeCount[judgeToScore[judge]]++;
			totalJudgeCount++;
			ReplayData currentReplay = CreateReplayFromJudgeCount(judgeCount, columnCount);
			float accuracy = ScoreMetrics.ComputeV1Accuracy(currentReplay);
			// Logger.LogDebug($"{closestNextReplayEvent.Time}: [{closestNextReplayEvent.Column}] {input.Kind} | {note.Kind} ({judgeToScore[judge]}) ({hitError}) ({accuracy})");

			if (nextEventType == typeof(ReplayInputEvent))
				nextNotes[closestNextReplayEvent.Column].Remove(attachedReplayEvent);
			else
				nextInputs[closestNextReplayEvent.Column].Remove(attachedReplayEvent);

			isAnyNoteLeft = nextNotes.Any(n => n.Value.Count > 0);
		}

		ReplayData finalReplay = CreateReplayFromJudgeCount(judgeCount, columnCount);
		float finalAccuracy = ScoreMetrics.ComputeV1Accuracy(finalReplay);

		Logger.LogDebug($"accuracy: {finalAccuracy}% (300g: {judgeCount["300g"]}, 300: {judgeCount["300"]}, 200: {judgeCount["200"]}, 100: {judgeCount["100"]}, 50: {judgeCount["50"]}, misses: {judgeCount["Miss"]})");
	}

	private void InitNextNotes(Dictionary<int, List<ReplayEvent>> nextNotes, BeatmapHitObject[] notes, int columnCount, int audioLeadIn) {
		for (int i = 0; i < columnCount; i++) nextNotes[i] = new();

		foreach (BeatmapHitObject note in notes) {
			int noteColumn = (int)Math.Clamp(MathF.Floor(note.X * columnCount / 512), 0, columnCount - 1);

			if (note is CircleHitObject circleHitObject)
				nextNotes[noteColumn].Add(new ReplayNoteEvent(circleHitObject.Time + audioLeadIn, ReplayNoteEventKind.Note, noteColumn));
			else if (note is HoldHitObject holdHitObject)
				nextNotes[noteColumn].AddRange([
					new ReplayNoteEvent(holdHitObject.Time + audioLeadIn, ReplayNoteEventKind.HoldNoteStart, noteColumn),
					new ReplayNoteEvent(holdHitObject.EndTime + audioLeadIn, ReplayNoteEventKind.HoldNoteEnd, noteColumn)
				]);
		}
	}

	private void InitNextInputs(Dictionary<int, List<ReplayEvent>> nextInputs, List<Input> inputs, int columnCount, ReplayData replay, int offset) {
		for (int i = 0; i < columnCount; i++) nextInputs[i] = [new ReplayInputEvent(0, ReplayInputEventKind.Release, i)];

		foreach (Input input in inputs) {
			for (int i = 0; i < columnCount; i++) {
				int inputTime = input.Timestamp - input.HoldTime - replay.StartDelay + offset;
				if (inputTime < 0) continue;
				if ((1 << i & input.Keys) > 0) {
					if (nextInputs[i].Last() is ReplayInputEvent lastInput && lastInput.Kind != ReplayInputEventKind.Press)
						nextInputs[i].Add(new ReplayInputEvent(inputTime, ReplayInputEventKind.Press, i));
				} else if (nextInputs[i].Last() is ReplayInputEvent lastInput && lastInput.Kind == ReplayInputEventKind.Press) {
					nextInputs[i].Add(new ReplayInputEvent(inputTime, ReplayInputEventKind.Release, i));
				}
			}
		}
	}

	private JudgeType GetJudgeFromHitError(int hitError, Dictionary<JudgeType, double> judgeWindows) {
		if (hitError > judgeWindows[JudgeType.Ok]) return JudgeType.NoInputMiss;

		foreach (var (judgeType, maxHitError) in judgeWindows)
			if (Math.Abs(hitError) <= maxHitError) return judgeType;

		return JudgeType.Ghost;
	}

	private JudgeType GetLNJudgeFromHitError(int startHitError, int endHitError, Dictionary<JudgeType, double> judgeWindows) {
		int combinedHitError = Math.Abs(startHitError) + Math.Abs(endHitError);

		if (Math.Abs(startHitError) <= judgeWindows[JudgeType.Perfect] * 1.2 && combinedHitError <= judgeWindows[JudgeType.Perfect] * 2.4)
			return JudgeType.Perfect;
		else if (Math.Abs(startHitError) <= judgeWindows[JudgeType.Great] * 1.1 && combinedHitError <= judgeWindows[JudgeType.Great] * 2.2)
			return JudgeType.Great;
		else if (Math.Abs(startHitError) <= judgeWindows[JudgeType.Good] && combinedHitError <= judgeWindows[JudgeType.Good] * 2)
			return JudgeType.Good;
		else if (Math.Abs(startHitError) <= judgeWindows[JudgeType.Ok] && combinedHitError <= judgeWindows[JudgeType.Ok] * 2)
			return JudgeType.Ok;

		return JudgeType.Ghost;
	}

	private ReplayEventCasesType GetReplayEventCaseType(ReplayInputEvent input, ReplayNoteEvent note) {
		if (input.Kind == ReplayInputEventKind.Press && note.Kind != ReplayNoteEventKind.HoldNoteEnd)
			return ReplayEventCasesType.ValidPress;
		if (input.Kind == ReplayInputEventKind.Release && note.Kind == ReplayNoteEventKind.HoldNoteEnd)
			return ReplayEventCasesType.ValidRelease;
		return ReplayEventCasesType.Ignored;
	}

	private ReplayData CreateReplayFromJudgeCount(Dictionary<string, short> judgeCount, int columnCount) {
		return new ReplayData(columnCount) {
			NbMax300s = judgeCount["300g"],
			Nb300s = judgeCount["300"],
			Nb200s = judgeCount["200"],
			Nb100s = judgeCount["100"],
			Nb50s = judgeCount["50"],
			NbMiss = judgeCount["Miss"]
		};
	}
}
