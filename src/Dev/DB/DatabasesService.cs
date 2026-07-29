using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using ReactiveUI;
using Rythmify.Core;
using Rythmify.Core.Beatmap;
using Rythmify.Core.Databases;
using Rythmify.Core.Judges;
using Rythmify.Core.Replay;
using Rythmify.Core.Shared;
using Rythmify.UI;

namespace Mania2mp4.Models;

public partial class DatabasesService : ObservableObject {
	public BeatmapDB BeatmapDB { get; private set; }
	public ScoreDB ScoreDB { get; private set; }
	public CollectionDB CollectionDB { get; private set; }
	public SessionList SessionList { get; private set; }
	public ThumbnailsDB ThumbnailsDB { get; private set; }

	private string _databasesFolder = "Databases";

	public event EventHandler DatabasesInitialized;

	public DatabasesService() {
		Directory.CreateDirectory(_databasesFolder);

		TryInit();
		InitThumbnailDatabase();
	}

	public void TryInit() {
		if (Paths.OsuDirectoryPath == null || Paths.OsuSongsDirectoryPath == null) {
			Logger.LogInfo($"[DatabasesService] One or more of the paths are not set");
			return;
		}

		Task.Run(Init);
	}

	private async Task Init() {
		await Task.Delay(500);

		try {
			BeatmapDB = BeatmapDBParser.Parse(Path.Combine(Paths.OsuDirectoryPath, "osu!.db"));
			ScoreDB = ScoreDBParser.Parse(Path.Combine(Paths.OsuDirectoryPath, "scores.db"), BeatmapDB);
			CollectionDB = CollectionDBParser.Parse(Path.Combine(Paths.OsuDirectoryPath, "collection.db"));

			SessionList = new SessionList(ScoreDB);

			DatabasesInitialized?.Invoke(this, EventArgs.Empty);

			// var session = SessionList.SessionsOrderedList.Where(s => s.Key == new DateTime(2026, 01, 01)).ElementAt(0).Value;
			// var session = SessionList.SessionsOrderedList.Where(s => s.Key == new DateTime(2026, 01, 08)).ElementAt(0).Value;
			var session = SessionList.SessionsOrderedList.Where(s => s.Key == new DateTime(2025, 08, 14)).ElementAt(0).Value;
			// var session = SessionList.SessionsOrderedList.Where(s => s.Key == new DateTime(2026, 04, 26)).ElementAt(0).Value;
			// var replay = session.Replays[1];
			List<ReplayData> replays = session.Replays;
			// List<ReplayData> replays = [session.Replays[1]];

			foreach (var replay in replays) {
				var realReplay = ReplayParser.Parse(replay.FilePath, 4, false);
				var beatmap = new BeatmapWithScores(BeatmapDB.Beatmaps[replay.BeatmapMD5]);
				beatmap.LoadBeatmap();

				Logger.LogDebug($"{beatmap.BeatmapDBInfo.SongTitle} [{beatmap.BeatmapDBInfo.Difficulty}] ({beatmap.BeatmapDBInfo.ManiaStarRating[(int)Mods.None]}*)");

				var res = ReplayProcessor.Process(beatmap, realReplay, -1);
			}
			// replay.DebugPrintAllInputs();

			Paths.Save();
		} catch (Exception e) {
			Logger.LogError($"[DatabasesService] Error: {e.Message}", e.StackTrace);
		}
	}

	public Bitmap GetThumbnailFromDB(BeatmapWithScores beatmap) {
		return ThumbnailsDB.GetThumbnail(beatmap);
	}

	public void SaveThumbnailDatabase() {
		ThumbnailsDBWriter.Write(ThumbnailsDB, Path.Combine(_databasesFolder, "thumbnails.db"));
	}

	private void InitThumbnailDatabase() {
		ThumbnailsDB = new();
		string thumbnailsDBPath = Path.Combine(_databasesFolder, "thumbnails.db");
		if (File.Exists(thumbnailsDBPath))
			ThumbnailsDB = ThumbnailsDBParser.Parse(thumbnailsDBPath);
	}
}
