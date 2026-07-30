using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Rythmify.Core.Game;

namespace Rythmify.UI;

public class JudgedInputRenderer
{
	private SkinRenderer _skinRenderer;
	private readonly ScreenMath _screenMath;
	private readonly Rect _bounds;

	private Dictionary<JudgeType, Color> judgedInputToColor = new () {
		{ JudgeType.Perfect, Color.FromRgb(3, 240, 252) },
		{ JudgeType.Great, Color.FromRgb(252, 248, 3) },
		{ JudgeType.Good, Color.FromRgb(61, 252, 3) },
		{ JudgeType.Ok, Color.FromRgb(17, 5, 232) },
		{ JudgeType.Meh, Color.FromRgb(146, 8, 189) },
		{ JudgeType.Miss, Color.FromRgb(224, 7, 14) },
		{ JudgeType.NoInputMiss, Color.FromRgb(224, 7, 14) },
	};

	private Dictionary<JudgeType, Bitmap> judgedInputToTexture;

	public JudgedInputRenderer(SkinRenderer skinRenderer, Rect bounds) {
		_skinRenderer = skinRenderer;
		_bounds = bounds;
		_screenMath = new ScreenMath(_bounds);

		judgedInputToTexture = new () {
			{ JudgeType.Perfect, GetJudgedInputTexture(JudgeType.Perfect) },
			{ JudgeType.Great, GetJudgedInputTexture(JudgeType.Great) },
			{ JudgeType.Good, GetJudgedInputTexture(JudgeType.Good) },
			{ JudgeType.Ok, GetJudgedInputTexture(JudgeType.Ok) },
			{ JudgeType.Meh, GetJudgedInputTexture(JudgeType.Meh) },
			{ JudgeType.Miss, GetJudgedInputTexture(JudgeType.Miss) },
			{ JudgeType.NoInputMiss, GetJudgedInputTexture(JudgeType.Miss) },
		};
	}

	// update judgedInput textures to fit width (ou juste update la scale ptet) ?
	public void UpdateSkinRenderer(SkinRenderer skinRenderer) {
		_skinRenderer = skinRenderer;
	}

	public void Render(JudgedInputPlayer JudgedInputPlayer, DrawingContext drawingContext) {
		foreach (var judgedInput in JudgedInputPlayer.RenderedJudgedInputs) {
			RenderGameNote(judgedInput, drawingContext);
		}
	}

	private void RenderGameNote(JudgedInputRenderInfo judgedInput, DrawingContext drawingContext) {
		var judgedInputTexture = judgedInputToTexture[judgedInput.Judge];

		var laneSize = _screenMath.GetLaneSize(judgedInput.Lane, _skinRenderer.GetSkin().ManiaSection);
		Vector2 scale = new(laneSize, 1);

		Vector2 screenSpacePos = new(
			_screenMath.GetLaneX(judgedInput.Lane, _skinRenderer.GetSkin().ManiaSection),
			_screenMath.PlayfieldToScreenSpaceY(judgedInput.Y) - 2 * scale.Y
		);

		var formattedText = new FormattedText(judgedInput.HitError, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 16, Brushes.White);

		Vector2 textScreenSpacePos = new(
			_screenMath.GetLaneX(judgedInput.Lane, _skinRenderer.GetSkin().ManiaSection),
			_screenMath.PlayfieldToScreenSpaceY(judgedInput.Y) - 2 * scale.Y
		);

		textScreenSpacePos.Y -= (float)formattedText.Height;

		var textBackgroundBitmap = GetBitmapFromRectangle(1, (int)formattedText.Height, Color.FromArgb(100, 0, 0, 0));

		Rendering.DrawScaled(drawingContext, textBackgroundBitmap, textScreenSpacePos, scale);
		Rendering.DrawScaledText(drawingContext, formattedText , new (textScreenSpacePos.X, textScreenSpacePos.Y));

		Rendering.DrawScaled(drawingContext, judgedInputTexture, screenSpacePos, scale);
	}

	private Bitmap GetJudgedInputTexture(JudgeType judgedInput) {
		// return Dispatcher.UIThread.Invoke(() => {
		// 	int width = 1;
		// 	int height = 2;

		// 	var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
		// 	using (var context = bitmap.CreateDrawingContext())
		// 	{
		// 		var brush = new SolidColorBrush(judgedInputToColor[judgedInput]);
		// 		context.DrawRectangle(brush, null, new Rect(0, 0, width, height));
		// 	}
		// 	return bitmap;
		// });
		return GetBitmapFromRectangle(1, 2, judgedInputToColor[judgedInput]);
	}

	private Bitmap GetBitmapFromRectangle(int width, int height, Color color) {
		return Dispatcher.UIThread.Invoke(() => {
			var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
			using (var context = bitmap.CreateDrawingContext())
			{
				var brush = new SolidColorBrush(color);
				context.DrawRectangle(brush, null, new Rect(0, 0, width, height));
			}
			return bitmap;
		});
	}
}
