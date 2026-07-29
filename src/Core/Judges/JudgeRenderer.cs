using System.Collections.Generic;
using System.Numerics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Rythmify.Core.Game;

namespace Rythmify.UI;

public class JudgeRenderer
{
	private SkinRenderer _skinRenderer;
	private readonly ScreenMath _screenMath;
	private readonly Rect _bounds;

	private Dictionary<JudgeType, Color> judgeToColor = new () {
		{ JudgeType.Perfect, Color.FromRgb(3, 240, 252) },
		{ JudgeType.Great, Color.FromRgb(252, 248, 3) },
		{ JudgeType.Good, Color.FromRgb(61, 252, 3) },
		{ JudgeType.Ok, Color.FromRgb(17, 5, 232) },
		{ JudgeType.Meh, Color.FromRgb(146, 8, 189) },
		{ JudgeType.Miss, Color.FromRgb(224, 7, 14) },
		{ JudgeType.NoInputMiss, Color.FromRgb(224, 7, 14) },
	};

	private Dictionary<JudgeType, Bitmap> judgeToTexture;

	public JudgeRenderer(SkinRenderer skinRenderer, Rect bounds) {
		_skinRenderer = skinRenderer;
		_bounds = bounds;
		_screenMath = new ScreenMath(_bounds);

		judgeToTexture = new () {
			{ JudgeType.Perfect, GetJudgeTexture(JudgeType.Perfect) },
			{ JudgeType.Great, GetJudgeTexture(JudgeType.Great) },
			{ JudgeType.Good, GetJudgeTexture(JudgeType.Good) },
			{ JudgeType.Ok, GetJudgeTexture(JudgeType.Ok) },
			{ JudgeType.Meh, GetJudgeTexture(JudgeType.Meh) },
			{ JudgeType.Miss, GetJudgeTexture(JudgeType.Miss) },
			{ JudgeType.NoInputMiss, GetJudgeTexture(JudgeType.Miss) },
		};
	}

	// update judge textures to fit width (ou juste update la scale ptet) ?
	public void UpdateSkinRenderer(SkinRenderer skinRenderer) {
		_skinRenderer = skinRenderer;
	}

	public void Render(JudgePlayer judgePlayer, DrawingContext drawingContext) {
		foreach (var judge in judgePlayer.RenderedJudges) {
			RenderGameNote(judge, drawingContext);
		}
	}

	private void RenderGameNote(JudgeRender judge, DrawingContext drawingContext) {
		var judgeTexture = judgeToTexture[judge.Judge];

		var laneSize = _screenMath.GetLaneSize(judge.Lane, _skinRenderer.GetSkin().ManiaSection);
		Vector2 scale = new(laneSize, 1);

		Vector2 screenSpacePos = new(
			_screenMath.GetLaneX(judge.Lane, _skinRenderer.GetSkin().ManiaSection),
			_screenMath.PlayfieldToScreenSpaceY(judge.Y) - 2 * scale.Y
		);

		Rendering.DrawScaled(drawingContext, judgeTexture, screenSpacePos, scale);
	}

	private Bitmap GetJudgeTexture(JudgeType judge) {
		return Dispatcher.UIThread.Invoke(() => {
			int width = 1;
			int height = 2;

			var bitmap = new RenderTargetBitmap(new PixelSize(width, height));
			using (var context = bitmap.CreateDrawingContext())
			{
				var brush = new SolidColorBrush(judgeToColor[judge]);
				context.DrawRectangle(brush, null, new Rect(0, 0, width, height));
			}
			return bitmap;
		});
	}
}
