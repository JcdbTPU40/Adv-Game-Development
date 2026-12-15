using System.Collections;
using System.IO;
using UnityEngine;
using Toufuku.Rescue;
using Toufuku.Rescue.Mock;

namespace Toufuku.Test
{
    /*
        足元の危険度と輪郭の見せ方を比べる動画を撮るための道具（チームでの話し合い用）

        再生中のシーンに付けると:
          ・GroundRingDirector の見せ方を visual に切りかえる
          ・まだ救える客の D を、客ごとにずらしながら 0→100 で回す（どの客もいろいろな D を通るので、全段階が1本の動画に入る）
            D は LockDanger で止めているので、撮っている間に黒客にはならない
          ・Time.captureFramerate で時間を1コマずつ進め、毎フレームの画面を JPG で書き出す
            （エディタが重くても、動画の中の時間は一定に進む）
        書き出したコマは ffmpeg で動画にする

        本番のゲームでは使わない。終わったら D のロックを外して自分を消す
    */
    public class DangerRingShowcaseRecorder : MonoBehaviour
    {
        public DangerRingVisualKind visual = DangerRingVisualKind.Enso;
        [Tooltip("ON なら、客の輪郭をモヤ（Mist）にしてから撮る")]
        public bool mistOutline = true;
        [Tooltip("撮る長さ（秒、動画の中の時間）")]
        public float seconds = 12f;
        [Tooltip("1秒あたりのコマ数")]
        public int fps = 30;
        [Tooltip("D が 0→100 を1周する秒数")]
        public float sweepSeconds = 10f;
        [Tooltip("撮りはじめる前に待つ秒数（見せ方の切りかえと客の入場を待つ）")]
        public float warmupSeconds = 1.5f;
        [Tooltip("コマを書き出すフォルダ")]
        public string outputDirectory = "";

        // 外から終わったかどうかを見るため
        public static bool Running { get; private set; }
        public static int FramesWritten { get; private set; }
        public static string LastError { get; private set; }

        int _prevCaptureFramerate;

        void OnEnable()
        {
            Running = true;
            FramesWritten = 0;
            LastError = null;
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            var director = FindFirstObjectByType<GroundRingDirector>();
            if (director != null)
            {
                director.Style.visual = visual;
                director.Scan();
            }
            else
            {
                LastError = "GroundRingDirector が見つからない";
            }

            var crowd = FindFirstObjectByType<MockCrowdDirector>();
            if (crowd != null)
                crowd.SetOutlineMode(mistOutline ? MockCustomerOutline.OutlineMode.Mist : MockCustomerOutline.OutlineMode.InvertedHull);

            if (!string.IsNullOrEmpty(outputDirectory)) Directory.CreateDirectory(outputDirectory);

            _prevCaptureFramerate = Time.captureFramerate;
            Time.captureFramerate = fps;

            float start = Time.time;
            int total = Mathf.RoundToInt(seconds * fps);
            int warmup = Mathf.RoundToInt(warmupSeconds * fps);

            for (int frame = -warmup; frame < total; frame++)
            {
                DriveDanger(Time.time - start);
                yield return new WaitForEndOfFrame();

                if (frame < 0 || string.IsNullOrEmpty(outputDirectory)) continue;

                Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
                byte[] jpg = shot.EncodeToJPG(92);
                Destroy(shot);
                File.WriteAllBytes(Path.Combine(outputDirectory, $"f_{frame:00000}.jpg"), jpg);
                FramesWritten++;
            }

            Finish();
        }

        // 客ごとにずらして D を回す。ずらし方は客のIDで決める（同じ客はずっと同じずれ）
        void DriveDanger(float t)
        {
            var targets = HitZoneTarget.Active;
            for (int i = 0; i < targets.Count; i++)
            {
                HitZoneTarget target = targets[i];
                if (target == null) continue;
                if (!target.TryGetComponent(out CustomerState state)) continue;
                if (!state.IsRescueTarget) continue;

                int id = Toufuku.Playtest.CustomerSpawnId.Of(target.gameObject);
                float offset = Mathf.Repeat(id * 0.61803f, 1f);
                float phase = Mathf.Repeat(t / Mathf.Max(0.1f, sweepSeconds) + offset, 1f);
                state.LockDanger(phase * CustomerStateMachine.MaxDanger);
            }
        }

        void Finish()
        {
            Time.captureFramerate = _prevCaptureFramerate;

            var targets = HitZoneTarget.Active;
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i] != null && targets[i].TryGetComponent(out CustomerState state) && state.IsDangerLocked)
                    state.UnlockDanger();
            }

            Running = false;
            Destroy(this);
        }

        void OnDisable()
        {
            if (Running)
            {
                Time.captureFramerate = _prevCaptureFramerate;
                Running = false;
            }
        }
    }
}
