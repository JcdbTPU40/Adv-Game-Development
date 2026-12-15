using Toufuku.Rescue;
using Toufuku.Rescue.Mock;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        巡回ルートで歩く客（MockCustomerWalker_Route を使う淡路さんの客）の見た目を、本番の客にそろえるクラス
          ・Animator に IsWalking（歩いているか）と Danger（危険度 D を 0〜1 にしたもの）を入れる
            Controller は CustomerPraySickSetup が作る（D ≥ 50 で SICK、PraySpot で待つあいだ PRAY）
            PraySpot で待っているか（Wait）は、淡路さんの MockCustomerAnimationController が入れる
          ・歩きのアニメの速さを、実際に進んでいる速さに合わせる（足がすべって見えないように）
            CustomerAnimatorBridge の「歩きのアニメの速さを進む速さに合わせる」と同じ考え方
            具合が悪い（SICK）あいだは、SICK のアニメに合わせた速さを使う
          ・モデルの足が地面にうまるときは、見た目だけ上へずらす（groundOffset）
            ルートは毎フレーム Update で y を 0 にもどすので、ここでは LateUpdate で足して、次の Update の前に引く
        どれも見た目だけ。ルートの進み方・当たり判定・D・R にはさわらない。Inspector の値を 0 にすれば切れる
    */
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public class RouteCustomerAnimSync : MonoBehaviour
    {
        static readonly int IsWalkingId = Animator.StringToHash("IsWalking");
        static readonly int DangerId = Animator.StringToHash("Danger");

        [Tooltip("見た目のモデル（Animator）。未設定なら子から探す。")]
        [SerializeField] Animator animator;
        [Tooltip("巡回ルートの歩き。未設定なら同じ GameObject から探す。")]
        [SerializeField] MockCustomerWalker_Route walker;
        [Tooltip("客の状態（危険度 D）。未設定なら同じ GameObject から探す。")]
        [SerializeField] CustomerState state;

        [Header("歩きのアニメを進む速さに合わせる")]
        [Tooltip("歩きのアニメがそのままの速さでちょうどよく見える移動の速さ（m/秒）。0 なら合わせない。")]
        [SerializeField, Min(0f)] float walkAnimMetersPerSecond = 1.2f;
        [Tooltip("SICK のアニメがそのままの速さでちょうどよく見える移動の速さ（m/秒）。0 なら歩きと同じ値を使う。")]
        [SerializeField, Min(0f)] float sickAnimMetersPerSecond = 0f;
        [Tooltip("SICK にする危険度（0〜1）。Controller の Sick への条件と同じにする。")]
        [SerializeField, Range(0f, 1f)] float sickFrom = 0.5f;
        [Tooltip("歩きのアニメの再生の速さの下限と上限（倍）。速すぎ・遅すぎで変に見えないように、このはばにおさえる。")]
        [SerializeField] Vector2 walkAnimSpeedRange = new Vector2(0.7f, 2.2f);

        [Header("足が地面にうまるモデル用")]
        [Tooltip("見た目を上へずらす高さ（m）。足が地面にうまるモデルだけ入れる。")]
        [SerializeField] float groundOffset = 0f;

        float _baseAnimSpeed = 1f;
        float _moveSpeed;
        Vector3 _lastPosition;
        float _appliedOffset;
        bool _hasIsWalking;
        bool _hasDanger;

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (walker == null) walker = GetComponent<MockCustomerWalker_Route>();
            if (state == null) state = GetComponent<CustomerState>();
            if (animator != null)
            {
                _baseAnimSpeed = animator.speed;
                // パラメータの無い Controller でも警告を出さないように、あるものだけ入れる
                foreach (AnimatorControllerParameter p in animator.parameters)
                {
                    if (p.nameHash == IsWalkingId && p.type == AnimatorControllerParameterType.Bool) _hasIsWalking = true;
                    if (p.nameHash == DangerId && p.type == AnimatorControllerParameterType.Float) _hasDanger = true;
                }
            }
            _lastPosition = transform.position;
        }

        // ほかのスクリプトより先に、前のフレームで足した高さを引いておく
        void Update()
        {
            RemoveOffset();
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 position = transform.position;
            if (dt > 0f)
            {
                Vector3 delta = position - _lastPosition;
                delta.y = 0f;
                // 1フレームだけのとびで足がばたつかないように、なめらかにする
                _moveSpeed = Mathf.Lerp(_moveSpeed, delta.magnitude / dt, 1f - Mathf.Exp(-12f * dt));
            }
            _lastPosition = position;

            if (animator != null)
            {
                bool walking = walker != null && walker.IsWalking;
                float danger = state != null && state.IsActive ? state.DangerNormalized : 0f;
                if (_hasIsWalking) animator.SetBool(IsWalkingId, walking);
                if (_hasDanger) animator.SetFloat(DangerId, danger);

                float speed = _baseAnimSpeed;
                float metersPerSecond = danger >= sickFrom && sickAnimMetersPerSecond > 0f ? sickAnimMetersPerSecond : walkAnimMetersPerSecond;
                if (walking && metersPerSecond > 0f)
                {
                    float lo = Mathf.Min(walkAnimSpeedRange.x, walkAnimSpeedRange.y);
                    float hi = Mathf.Max(walkAnimSpeedRange.x, walkAnimSpeedRange.y);
                    speed *= Mathf.Clamp(_moveSpeed / metersPerSecond, lo, hi);
                }
                animator.speed = speed;
            }

            if (groundOffset != 0f)
            {
                transform.position = position + Vector3.up * groundOffset;
                _appliedOffset = groundOffset;
            }
        }

        void OnDisable()
        {
            RemoveOffset();
            if (animator != null) animator.speed = _baseAnimSpeed;
        }

        void RemoveOffset()
        {
            if (_appliedOffset == 0f) return;
            transform.position -= Vector3.up * _appliedOffset;
            _appliedOffset = 0f;
        }
    }
}
