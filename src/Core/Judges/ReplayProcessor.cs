using System;
using System.Collections.Generic;
using System.Linq;
using Rythmify.Core;
using Rythmify.Core.Beatmap;
using Rythmify.Core.Replay;

public enum ReplayNoteEventKind {
	Note,
	HoldNoteStart,
	HoldNoteEnd
}

public enum ReplayInputEventKind {
	Press,
	Release
}

public enum JudgeType {
	NoInputMiss,
	Ghost,
	Miss,
	Meh,
	Ok,
	Good,
	Great,
	Perfect
}

enum ReplayEventCaseType {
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

class HoldNoteJudgeInfo {
	public int StartHitError;
	public int EndHitError;
	public bool IsIn50Mode;
}

public class JudgedInput {
	public int Timestamp;
	public JudgeType Judge;
	public int Column;
	public int NoteTimestamp;
	public int HitError;

	public JudgedInput(int timestamp, JudgeType judge, int column, int noteTimestamp, int hitError) {
		Timestamp = timestamp;
		Judge = judge;
		Column = column;
		NoteTimestamp = noteTimestamp;
		HitError = hitError;
	}
}

public class ProcessedReplayResult {
	public ReplayData Score;
	public List<JudgedInput> JudgedInputs;
}

public static class ReplayProcessor {
	public static ProcessedReplayResult Process(BeatmapWithScores beatmap, ReplayData replay, int inputOffset) {
		var processor = new ReplayProcessorInternal();
		return processor.Process(beatmap, replay, inputOffset);
	}

	private class ReplayProcessorInternal {
		private Dictionary<int, List<ReplayEvent>> nextNotes = new();
		private Dictionary<int, List<ReplayEvent>> nextInputs = new();
		private Dictionary<JudgeType, double> judgeWindows = new();
		private Dictionary<JudgeType, short> judgeCountByType = new(); // voir plus bas
		private HoldNoteJudgeInfo[] holdNotesJudgeInfos;
		private List<JudgedInput> timedJudges = new();
		private int columnCount;

		public ProcessedReplayResult Process(BeatmapWithScores beatmap, ReplayData replay, int inputOffset) {
			ProcessReplay(beatmap, replay, inputOffset);
			return new ProcessedReplayResult() {
				Score = CreateReplayFromJudgeCount(columnCount),
				JudgedInputs = timedJudges
			};
		}

		private void ProcessReplay(BeatmapWithScores beatmap, ReplayData replay, int inputOffset) {
			var inputs = replay.Inputs;
			var notes = beatmap.Beatmap.HitObjects;
			var audioLeadIn = beatmap.Beatmap.GeneralData.AudioLeadIn;
			var OD = beatmap.BeatmapDBInfo.OverallDifficulty;

			columnCount = (int)beatmap.BeatmapDBInfo.CircleSize;
			holdNotesJudgeInfos = new HoldNoteJudgeInfo[columnCount];

			judgeWindows = new () {
				{ JudgeType.Perfect, 16 + 0.5 },
				{ JudgeType.Great, Math.Floor(64 - 3 * OD) + 0.5 },
				{ JudgeType.Good, Math.Floor(97 - 3 * OD) + 0.5 },
				{ JudgeType.Ok, Math.Floor(127 - 3 * OD) + 0.5 },
				{ JudgeType.Meh, Math.Floor(151 - 3 * OD) + 0.5 },
				{ JudgeType.Miss, Math.Floor(188 - 3 * OD) + 0.5 }
			};

			judgeCountByType = new () {
				{ JudgeType.Perfect, 0 },
				{ JudgeType.Great, 0 },
				{ JudgeType.Good, 0 },
				{ JudgeType.Ok, 0 },
				{ JudgeType.Meh, 0 },
				{ JudgeType.Miss, 0 },
				{ JudgeType.NoInputMiss, 0 },
			};

			InitNextNotes(nextNotes, notes, columnCount, audioLeadIn);
			InitNextInputs(nextInputs, inputs, columnCount, replay, inputOffset);

			while (ProcessNextEvent()) {}

			LogCurrentReplayStats();
		}

		private bool ProcessNextEvent() {
			var closestNextNote = nextNotes.Min(n => n.Value.FirstOrDefault());
			var closestNextInput = nextInputs.Min(n => n.Value.FirstOrDefault());

			// to delete because it should be useless
			if (closestNextNote == null && closestNextInput == null)
				return false;

			if (TryHandleOrphanEvent(closestNextNote, closestNextInput))
				return true;

			JudgeEventPair(closestNextNote, closestNextInput);
			return nextNotes.Any(n => n.Value.Count > 0);
		}

		private void JudgeEventPair(ReplayEvent closestNextNote, ReplayEvent closestNextInput) {
			var info = new ReplayJudgmentInfo(closestNextNote, closestNextInput, nextNotes, nextInputs);
			RemoveEvent(info.NextEvent);

			int hitError = info.Input.Time - info.Note.Time;
			JudgeType judge = GetJudgeFromHitError(hitError, judgeWindows);
			ReplayEventCaseType eventCase = GetReplayEventCaseType(info.Input, info.Note);
			StoreHoldNoteInfos(info.Note, eventCase, judge, hitError, holdNotesJudgeInfos);

			if (eventCase == ReplayEventCaseType.Ignored || judge == JudgeType.Ghost)
				return;

			if (info.Note.Kind == ReplayNoteEventKind.HoldNoteEnd)
				judge = GetLNJudge(holdNotesJudgeInfos[info.Note.Column], judgeWindows);

			if (judge != JudgeType.NoInputMiss)
				RemoveEvent(info.AttachedEvent);

			if (info.Note.Kind == ReplayNoteEventKind.HoldNoteStart)
				return;

			RecordJudgement(info.Input.Time, judge, info.Input.Column, info.Note.Time, hitError);
			// LogCurrentReplayStats();
		}

		// marche pour les deux listes car on regarde juste le type réel de l'event
		private void RemoveEvent(ReplayEvent evt) {
			var list = evt is ReplayInputEvent ? nextInputs : nextNotes;
			list[evt.Column].Remove(evt);
		}

		private void RecordJudgement(int timestamp, JudgeType judge, int column, int noteTimestamp, int hitError) {
			judgeCountByType[judge]++;
			timedJudges.Add(new (timestamp, judge, column, noteTimestamp, hitError));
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

		private JudgeType GetLNJudge(HoldNoteJudgeInfo lnJudgeInfo, Dictionary<JudgeType, double> judgeWindows) {
			int startHitError = Math.Abs(lnJudgeInfo.StartHitError);
			int endHitError = Math.Abs(lnJudgeInfo.EndHitError);

			if (lnJudgeInfo.EndHitError > judgeWindows[JudgeType.Ok]) return JudgeType.Miss;
			else if (lnJudgeInfo.IsIn50Mode) return JudgeType.Meh;

			int combinedHitError = startHitError + endHitError;

			if (startHitError <= judgeWindows[JudgeType.Perfect] * 1.2 && combinedHitError <= judgeWindows[JudgeType.Perfect] * 2.4)
				return JudgeType.Perfect;
			else if (startHitError <= judgeWindows[JudgeType.Great] * 1.1 && combinedHitError <= judgeWindows[JudgeType.Great] * 2.2)
				return JudgeType.Great;
			else if (startHitError <= judgeWindows[JudgeType.Good] && combinedHitError <= judgeWindows[JudgeType.Good] * 2)
				return JudgeType.Good;
			else if (startHitError <= judgeWindows[JudgeType.Ok] && combinedHitError <= judgeWindows[JudgeType.Ok] * 2)
				return JudgeType.Ok;

			return JudgeType.Meh;
		}

		private ReplayEventCaseType GetReplayEventCaseType(ReplayInputEvent input, ReplayNoteEvent note) {
			if (input.Kind == ReplayInputEventKind.Press && note.Kind != ReplayNoteEventKind.HoldNoteEnd)
				return ReplayEventCaseType.ValidPress;
			if (input.Kind == ReplayInputEventKind.Release && note.Kind == ReplayNoteEventKind.HoldNoteEnd)
				return ReplayEventCaseType.ValidRelease;
			return ReplayEventCaseType.Ignored;
		}

		private ReplayData CreateReplayFromJudgeCount(int columnCount) {
			return new ReplayData(columnCount) {
				NbMax300s = judgeCountByType[JudgeType.Perfect],
				Nb300s = judgeCountByType[JudgeType.Great],
				Nb200s = judgeCountByType[JudgeType.Good],
				Nb100s = judgeCountByType[JudgeType.Ok],
				Nb50s = judgeCountByType[JudgeType.Meh],
				NbMiss = (short)(judgeCountByType[JudgeType.Miss] + judgeCountByType[JudgeType.NoInputMiss])
			};
		}

		private void StoreHoldNoteInfos(ReplayNoteEvent note, ReplayEventCaseType replayEventCase, JudgeType judge, int hitError, HoldNoteJudgeInfo[] holdNotesJudgeInfos) {
			if (note.Kind == ReplayNoteEventKind.HoldNoteStart && replayEventCase != ReplayEventCaseType.Ignored && judge != JudgeType.Ghost) {
				holdNotesJudgeInfos[note.Column] = new() { StartHitError = hitError };
				if (judge == JudgeType.NoInputMiss)
					holdNotesJudgeInfos[note.Column].IsIn50Mode = true;
			} else if (note.Kind == ReplayNoteEventKind.HoldNoteEnd) {
				if (replayEventCase == ReplayEventCaseType.Ignored || judge == JudgeType.Ghost)
					holdNotesJudgeInfos[note.Column].IsIn50Mode = true;
				else
					holdNotesJudgeInfos[note.Column].EndHitError = hitError;
			}
		}

		private bool TryHandleOrphanEvent(ReplayEvent? closestNextNote, ReplayEvent? closestNextInput) {
			if (closestNextNote != null && (closestNextInput == null || closestNextNote.Time < closestNextInput.Time) && nextInputs[closestNextNote.Column].Count == 0) {
				RecordJudgement(closestNextNote.Time, JudgeType.Miss, closestNextNote.Column, closestNextNote.Time, 0);
				nextNotes[closestNextNote.Column].Remove(closestNextNote);
				return true;
			} else if (closestNextInput != null && (closestNextNote == null || closestNextInput.Time <= closestNextNote.Time) && nextNotes[closestNextInput.Column].Count == 0) {
				nextInputs[closestNextInput.Column].Remove(closestNextInput);
				return true;
			}

			return false;
		}

		private void LogCurrentReplayStats() {
			ReplayData finalReplay = CreateReplayFromJudgeCount(columnCount);
			float finalAccuracy = ScoreMetrics.ComputeV1Accuracy(finalReplay);

			Logger.LogDebug($"accuracy: {finalAccuracy}% (300g: {judgeCountByType[JudgeType.Perfect]}, 300: {judgeCountByType[JudgeType.Great]}, 200: {judgeCountByType[JudgeType.Good]}, 100: {judgeCountByType[JudgeType.Ok]}, 50: {judgeCountByType[JudgeType.Meh]}, misses: {judgeCountByType[JudgeType.Miss]})");
		}
	}
}

