using System.Collections.Generic;
using UnityEngine;

namespace Toufuku.Menu
{
    // メインメニューの画面の名前。シーンに番号で残るので、順番は変えない（足すときは最後に足す）
    public enum MenuPageId { Intro, SwingPrompt, Omamori, Logo, Top, StageMap, Settings, QuitConfirm }

    /*
        メインメニューの1画面（MainMenuCanvas の下の Page_〜 に付ける）

        ・MainMenu が、今の画面だけを見せて、ほかはフェードで消す（CanvasGroup の alpha と、GameObject の ON/OFF）
          シーンではどの画面を ON にしておいてもよい（起動したときに MainMenu がそろえる）
        ・items は、選べる項目を左（上）から順に。大幣を傾けると、この順でとなりへ動く
        ・animator を入れておくと、画面を開くたびに頭から再生しなおす
        ・slide が ON の画面どうしを行き来するときは、フェードではなく横にすべって切りかわる（slot が大きいほうが右）
        ・depth がちがう画面へ行くときは、背景の鳥居へ進んでくぐる（大きいほうが奥）。もどるときは手前へ引く
    */
    [RequireComponent(typeof(CanvasGroup))]
    public class MenuPage : MonoBehaviour
    {
        public MenuPageId id;
        [Tooltip("ON なら演出の画面（項目を選ばない。決める・クリックで先へ進む）")]
        public bool cinematic;

        [Header("もどる（Esc）")]
        public bool canGoBack;
        public MenuPageId back;

        [Header("項目（傾けて動く順）")]
        public List<MenuEntry> items = new List<MenuEntry>();
        [Tooltip("開いたときに選んでおく項目（items の番号）")]
        public int defaultIndex;

        [Header("背景の見え方（この画面のあいだ）")]
        [Tooltip("寄り（1 で全景、大きいほど鳥居に寄る）")]
        public float zoom = 1f;
        [Tooltip("背景を上下にずらす（ピクセル。マイナスで下を見る）")]
        public float offsetY;
        [Tooltip("背景を暗くする（0 でそのまま、1 でまっくら）")]
        [Range(0f, 1f)] public float dim;

        [Header("横にならぶ画面（なくてもよい）")]
        [Tooltip("ON の画面どうしを行き来するときは、フェードではなく横にすべって切りかわる")]
        public bool slide;
        [Tooltip("ならびの位置（0 が左はし。1 大きいごとに、画面1つぶん右）")]
        public int slot;

        [Header("奥ゆき（なくてもよい）")]
        [Tooltip("奥ゆきの位置（大きいほど鳥居の奥）。ちがう画面へ行くときは、鳥居へ進む／手前へもどる動きで切りかわる")]
        public int depth;

        [Header("動き（なくてもよい）")]
        [Tooltip("画面を開くたびに頭から再生しなおす Animator")]
        public Animator animator;

        CanvasGroup _group;
        public CanvasGroup Group => _group != null ? _group : (_group = GetComponent<CanvasGroup>());

        // 動きを頭から
        public void Restart()
        {
            if (animator == null || !animator.isActiveAndEnabled) return;
            animator.Rebind();
            animator.Update(0f);
        }
    }
}
