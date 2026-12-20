using UnityEngine;
using UnityEngine.UI;
using Toufuku.Hud;

/// <summary>
/// Hides the daily-best rows in the generated score HUD and trims the washi panel to the current score row.
/// Attach beside ScoreBoardHud in scenes that should not show a high score.
/// </summary>
[DefaultExecutionOrder(1000)]
public sealed class TrimBestScoreHud : MonoBehaviour
{
    private void Start()
    {
        Transform boardTransform = transform.Find("ScoreBoardHudCanvas/ScoreBoard");
        if (boardTransform == null)
        {
            Debug.LogWarning("ScoreBoardHudCanvas/ScoreBoard was not found; high-score rows could not be hidden.", this);
            return;
        }

        Transform bestLabelRow = boardTransform.Find("BestLabelRow");
        Transform bestRow = boardTransform.Find("BestRow");
        if (bestLabelRow != null) bestLabelRow.gameObject.SetActive(false);
        if (bestRow != null) bestRow.gameObject.SetActive(false);

        RectTransform board = boardTransform as RectTransform;
        RectTransform scoreRow = boardTransform.Find("EnRow") as RectTransform;
        if (board == null || scoreRow == null)
        {
            Debug.LogWarning("ScoreBoard or EnRow has no RectTransform; the washi panel could not be trimmed.", this);
            return;
        }

        float horizontalPadding = Mathf.Max(0f, (board.rect.width - scoreRow.rect.width) * 0.5f);
        float topInset = Mathf.Max(0f, -scoreRow.anchoredPosition.y);
        float trimmedHeight = topInset + scoreRow.rect.height + horizontalPadding;
        board.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, trimmedHeight);

        Transform washiTransform = boardTransform.Find("Washi");
        Image washi = washiTransform != null ? washiTransform.GetComponent<Image>() : null;
        if (washi != null)
        {
            washi.sprite = HudShapes.WashiBand(new Vector2(board.rect.width, trimmedHeight));
        }
    }
}