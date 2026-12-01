using Toufuku.Rescue;
using Toufuku.Rescue.Mock;
using UnityEngine;

namespace Toufuku.Scenery
{
    /*
        客の状態を Animator のパラメータへ渡す（客の仮モデル用。デザイン班のモデルに差しかえても同じパラメータで動く）
          IsWalking（bool） : 鳥居から定位置まで・移動客の往復・鳥居へもどる退場のあいだ
          Danger（float）   : 危険度 D を 0〜1 にしたもの。0.5 から焦りだす（D≥50 で危険円が出るのと同じ）
          Black（bool）     : 黒客になった（終端。もどらない）
          Rescued（trigger）: 救済された（喜んでおじぎしてから帰る）
          Correct（trigger）: 正しい色が当たった（うなずく）。鳥居で振り返って会釈するときにも使う
          Wrong（trigger）  : ちがう色が当たった（首を横にふる）
        向き: 歩いているあいだは進む方向、立っているあいだはカメラの方を向く。
              集団客（#93）は立っているあいだ、カメラと仲間のあいだを向いて、ときどき仲間の方に向きなおる（話しているように見せる）
              悩みが消えて仲間を待っているあいだは、喜ぶリアクションのあいだカメラの方を向いて、そのあとほとんど仲間の方を向く。
              参道のとちゅうで立ち止まっているあいだ（#93）は、歩いていた向きを中心にゆっくり左右を見回す。
              回すのは見た目（Animator の付いた子）だけで、当たり判定や輪郭の帯の計算に使う本体の向きは変えない

        自然に見せるための動き（どれも見た目だけ。D・R・当たり判定・退場の秒数にはさわらない。Inspector の値を 0 にすれば切れる）:
          ・歩きのアニメの速さを、実際に進んでいる速さに合わせる（足がすべって見えないように）
          ・定位置に着いたら、少しだけ左右を見回してからカメラの方を向く
          ・笑顔が伝わってきたら（SmileCarrier.Propagated）、救われた客の方を一瞬見る
          ・危険度 D が上がると2段階で落ち着きがなくなる（そわそわ → あわてる）
          ・救われた客は軽い足取りで、黒客は前かがみでとぼとぼ帰る
          ・救われた客は出口で振り返って会釈する（CustomerMotion.IsFarewell）
    */
    [DisallowMultipleComponent]
    public class CustomerAnimatorBridge : MonoBehaviour
    {
        static readonly int IsWalkingId = Animator.StringToHash("IsWalking");
        static readonly int DangerId = Animator.StringToHash("Danger");
        static readonly int BlackId = Animator.StringToHash("Black");
        static readonly int RescuedId = Animator.StringToHash("Rescued");
        static readonly int CorrectId = Animator.StringToHash("Correct");
        static readonly int WrongId = Animator.StringToHash("Wrong");

        [Tooltip("見た目のモデル（Animator）。未設定なら子から探す。")]
        [SerializeField] Animator animator;
        [Tooltip("1秒に回る角度の上限。")]
        [SerializeField, Min(0f)] float turnSpeed = 540f;
        [Tooltip("この速さ（m/秒）より遅い移動は、歩きの向きに使わない（押し合いの小さなずれで向きが変わらないように）。")]
        [SerializeField, Min(0f)] float minFacingSpeed = 0.3f;
        [Tooltip("客ごとの動きの速さのばらつき（±割合）。全員がそろって動かないように。")]
        [SerializeField, Range(0f, 0.3f)] float speedJitter = 0.1f;
        [Tooltip("集団客（#93）が立っているときに仲間の方を向く割合のはば（0 ならカメラ、1 なら仲間）。時間でこの中をゆっくり行き来する。")]
        [SerializeField] Vector2 groupFacingRange = new Vector2(0.2f, 0.7f);
        [Tooltip("集団客が悩みが消えて仲間を待っているあいだに、仲間の方を向く割合。")]
        [SerializeField, Range(0f, 1f)] float groupWaitingFacing = 0.85f;
        [Tooltip("集団客が向きを変える速さ（大きいほどひんぱんに向きなおる）。")]
        [SerializeField, Min(0f)] float groupFacingTempo = 0.25f;
        [Tooltip("集団客が救えてから喜ぶリアクションをする秒数。このあいだはカメラの方を向いて、そのあと仲間の方へ向きなおる。")]
        [SerializeField, Min(0f)] float rejoiceSeconds = 1.5f;
        [Tooltip("参道で立ち止まったときに見回す角度（歩いていた向きから左右それぞれ、度）。")]
        [SerializeField, Range(0f, 90f)] float lookAroundAngle = 50f;
        [Tooltip("見回す速さ（1秒に左右を何往復するか）。")]
        [SerializeField, Min(0f)] float lookAroundTempo = 0.6f;

        [Header("歩きのアニメを進む速さに合わせる")]
        [Tooltip("歩きのアニメがそのままの速さでちょうどよく見える移動の速さ（m/秒）。0 なら合わせない（前と同じ）。")]
        [SerializeField, Min(0f)] float walkAnimMetersPerSecond = 1.2f;
        [Tooltip("歩きのアニメの再生の速さの下限と上限（倍）。速すぎ・遅すぎで変に見えないように、このはばにおさえる。")]
        [SerializeField] Vector2 walkAnimSpeedRange = new Vector2(0.7f, 2.2f);

        [Header("定位置に着いたとき")]
        [Tooltip("着いてから左右を見回す秒数。0 なら見回さない。移動客はすぐ歩き出すので見回さない。")]
        [SerializeField, Min(0f)] float arrivalLookSeconds = 1.2f;
        [Tooltip("見回す角度（カメラの方から左右それぞれ、度）。")]
        [SerializeField, Range(0f, 90f)] float arrivalLookAngle = 35f;

        [Header("笑顔が伝わってきたとき")]
        [Tooltip("救われた客の方を見ている秒数。0 なら見ない。")]
        [SerializeField, Min(0f)] float neighbourGlanceSeconds = 1.0f;

        [Header("焦り方（2段階）")]
        [Tooltip("そわそわし始める危険度（0〜1）。危険円が出るのと同じ 0.5。")]
        [SerializeField, Range(0f, 1f)] float restlessFrom = 0.5f;
        [Tooltip("あわて始める危険度（0〜1）。")]
        [SerializeField, Range(0f, 1f)] float panicFrom = 0.75f;
        [Tooltip("そわそわしているときに、カメラの方から目をそらす角度（度）。")]
        [SerializeField, Range(0f, 60f)] float restlessGlanceAngle = 12f;
        [Tooltip("あわてているときに、きょろきょろする角度（度）。")]
        [SerializeField, Range(0f, 60f)] float panicGlanceAngle = 30f;
        [Tooltip("そわそわ・あわてているときに向きを変える速さ（x: そわそわ、y: あわてる）。")]
        [SerializeField] Vector2 glanceTempo = new Vector2(0.4f, 1.5f);
        [Tooltip("あわてているときのアニメの速さ（倍）。1 なら変えない。")]
        [SerializeField, Min(0.1f)] float panicAnimSpeed = 1.3f;

        [Header("帰り方")]
        [Tooltip("救われた客が帰るときに、1歩ごとにはずむ高さ（m）。0 ならはずまない。")]
        [SerializeField, Min(0f)] float rescuedBobHeight = 0.03f;
        [Tooltip("黒客が帰るときの前かがみの角度（度）。0 ならかがまない。")]
        [SerializeField, Range(0f, 30f)] float blackLeanAngle = 9f;
        [Tooltip("黒客が帰るときに、1歩ごとに左右へゆれる角度（度）。")]
        [SerializeField, Range(0f, 15f)] float blackSwayAngle = 3f;
        [Tooltip("はずむ・ゆれるの1歩の長さ（m）。")]
        [SerializeField, Min(0.1f)] float stepLength = 0.7f;

        CustomerState _state;
        MockCustomerWalker _walker;
        CustomerGroupMember _groupMember;
        CustomerMotion _motion;
        float _facingSeed;
        Transform _model;
        Transform _camera;
        Vector3 _lastPosition;
        Vector3 _walkDirection = Vector3.back;

        // 客ごとのばらつきを入れた、もとのアニメの速さ
        float _baseAnimSpeed = 1f;
        // なめらかにした今の移動の速さ（m/秒）
        float _moveSpeed;
        // 左右の向き（前かがみ・ゆれを足す前）。_model.rotation から読みもどすと、足したぶんがまじるので別に持つ
        Quaternion _yaw = Quaternion.identity;
        // 前かがみの今の角度（度）
        float _lean;
        // 帰り道で歩いた歩数（はずむ・ゆれるの位相）
        float _stepPhase;
        Vector3 _modelBaseLocalPosition;
        bool _bobApplied;
        float _arrivalLookStart = -1f;
        Transform _glanceTarget;
        float _glanceUntil = -1f;
        bool _wasFarewell;

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            _state = GetComponent<CustomerState>();
            _walker = GetComponent<MockCustomerWalker>();
            _facingSeed = Random.Range(0f, 100f);
            _model = animator != null ? animator.transform : null;
            _lastPosition = transform.position;
            if (_model != null)
            {
                _yaw = _model.rotation;
                _modelBaseLocalPosition = _model.localPosition;
            }
        }

        void OnEnable()
        {
            SmileCarrier.Propagated += OnSmilePropagated;
            if (_walker != null) _walker.Arrived += OnArrived;
            if (_state == null) return;
            _state.onCorrectColorHit.AddListener(OnCorrect);
            _state.onWrongColorHit.AddListener(OnWrong);
            _state.onRescued.AddListener(OnRescued);
        }

        void OnDisable()
        {
            SmileCarrier.Propagated -= OnSmilePropagated;
            if (_walker != null) _walker.Arrived -= OnArrived;
            if (_state == null) return;
            _state.onCorrectColorHit.RemoveListener(OnCorrect);
            _state.onWrongColorHit.RemoveListener(OnWrong);
            _state.onRescued.RemoveListener(OnRescued);
        }

        void Start()
        {
            if (animator == null) return;
            _baseAnimSpeed = 1f + Random.Range(-speedJitter, speedJitter);
            animator.speed = _baseAnimSpeed;
            // 待機の呼吸がそろわないように、始まる位置をずらす
            animator.Update(0f);
            var info = animator.GetCurrentAnimatorStateInfo(0);
            animator.Play(info.fullPathHash, 0, Random.value);
            if (Camera.main != null) _camera = Camera.main.transform;
            // 集団客（#93）は出す側が作った直後に CustomerGroupMember を付けるので、Start の時点ではもう付いている
            _groupMember = GetComponent<CustomerGroupMember>();
            // CustomerMotion（#62）も出す側が作った直後に付ける
            _motion = GetComponent<CustomerMotion>();
        }

        void Update()
        {
            if (animator == null) return;

            // #93: 参道のとちゅうで立ち止まっている間は、歩きのアニメを止める
            bool paused = _walker != null && _walker.IsPaused;
            // 出口で振り返っている間・往復のはしで立ち止まっている間は、歩いていない
            bool farewell = _motion != null && _motion.IsFarewell;
            bool turning = _motion != null && _motion.IsTurning;
            // 鳥居へもどる帰り道と移動客の往復（CustomerMotion）も歩いている。入れないとカメラを向いたまま後ろへすべる
            bool walking = (_walker != null && _walker.IsWalking && !paused)
                           || (_motion != null && ((_motion.IsExiting && !farewell) || (_motion.IsPatrolling && !turning)));
            animator.SetBool(IsWalkingId, walking);
            if(walking)
            {
                animator.SetInteger("Speed", 0);
            }
            else if (!walking)
            {
                animator.SetInteger("Speed", 4);
            }

            float danger = _state != null && _state.IsActive ? _state.DangerNormalized : 0f;
            if (_state != null)
            {
                animator.SetFloat(DangerId, danger);
                animator.SetBool(BlackId, _state.IsBlack);
            }

            // 出口に着いて振り返った瞬間に、1回だけ会釈する
            if (farewell && !_wasFarewell) animator.SetTrigger(CorrectId);
            _wasFarewell = farewell;

            float dt = Time.deltaTime;
            MeasureMovement(dt);
            UpdateAnimatorSpeed(walking, danger);
            UpdateFacing(walking, paused, farewell, danger, dt);
            UpdateExitPosture(walking, dt);
        }

        // 前のフレームからどれだけ進んだかを測って、歩く向きと速さを更新する
        void MeasureMovement(float dt)
        {
            Vector3 position = transform.position;
            Vector3 delta = position - _lastPosition;
            delta.y = 0f;
            _lastPosition = position;
            if (dt <= 0f) return;

            float speed = delta.magnitude / dt;
            if (speed >= minFacingSpeed) _walkDirection = delta.normalized;
            // 1フレームだけのとびで足がばたつかないように、なめらかにする
            _moveSpeed = Mathf.Lerp(_moveSpeed, speed, 1f - Mathf.Exp(-12f * dt));
        }

        // 歩いているあいだは進む速さに足を合わせる。あわてているあいだは少し速く動く
        void UpdateAnimatorSpeed(bool walking, float danger)
        {
            float speed = _baseAnimSpeed;
            if (walking)
            {
                if (walkAnimMetersPerSecond > 0f)
                {
                    float lo = Mathf.Min(walkAnimSpeedRange.x, walkAnimSpeedRange.y);
                    float hi = Mathf.Max(walkAnimSpeedRange.x, walkAnimSpeedRange.y);
                    speed *= Mathf.Clamp(_moveSpeed / walkAnimMetersPerSecond, lo, hi);
                }
            }
            else if (danger >= panicFrom && panicFrom > 0f)
            {
                speed *= panicAnimSpeed;
            }
            animator.speed = speed;
        }

        void UpdateFacing(bool walking, bool paused, bool farewell, float danger, float dt)
        {
            if (_model == null) return;

            Vector3 position = transform.position;
            Vector3 forward;
            if (walking)
            {
                forward = _walkDirection;
            }
            else if (farewell)
            {
                // 歩いてきた方（神社の方）へ振り返る
                forward = _motion.ExitOrigin - position;
                forward.y = 0f;
                if (forward.sqrMagnitude < 1e-6f) forward = -_walkDirection;
            }
            else if (paused)
            {
                // 歩いていた向きを中心に、左右をゆっくり見回す（客ごとに始まりをずらす）
                float angle = Mathf.Sin((Time.time * lookAroundTempo + _facingSeed) * Mathf.PI * 2f) * lookAroundAngle;
                forward = Quaternion.AngleAxis(angle, Vector3.up) * _walkDirection;
            }
            else if (_camera != null)
            {
                forward = _camera.position - position;
                forward.y = 0f;
                forward = BlendTowardGroup(forward, position);
                forward = ApplyStandingLook(forward, position, danger);
            }
            else
            {
                forward = transform.forward;
            }
            if (forward.sqrMagnitude < 1e-6f) return;

            Quaternion target = Quaternion.LookRotation(forward.normalized, Vector3.up);
            _yaw = Quaternion.RotateTowards(_yaw, target, turnSpeed * dt);
            _model.rotation = _yaw;
        }

        /*
            立っているあいだの、カメラの方からのよそ見。優先する順に
              1) 笑顔が伝わってきた: 救われた客の方を見る
              2) 定位置に着いたばかり: 左 → 右 → 正面と1回見回す
              3) 危険度が高い: そわそわ（小さくゆっくり）／あわてる（大きくはやく）
            どれも短いあいだだけで、すぐカメラの方へもどる（悩みを見分けやすいように、正面を向いている時間を長くする）
        */
        Vector3 ApplyStandingLook(Vector3 toCamera, Vector3 position, float danger)
        {
            if (toCamera.sqrMagnitude < 1e-6f) return toCamera;
            bool active = _state == null || _state.IsActive;

            if (active && _glanceTarget != null && Time.time < _glanceUntil)
            {
                Vector3 toNeighbour = _glanceTarget.position - position;
                toNeighbour.y = 0f;
                if (toNeighbour.sqrMagnitude > 0.01f) return toNeighbour;
            }

            if (_arrivalLookStart >= 0f && arrivalLookSeconds > 0f)
            {
                float progress = (Time.time - _arrivalLookStart) / arrivalLookSeconds;
                if (progress < 1f)
                    return Quaternion.AngleAxis(Mathf.Sin(progress * Mathf.PI * 2f) * arrivalLookAngle, Vector3.up) * toCamera;
                _arrivalLookStart = -1f;
            }

            if (active && danger >= restlessFrom && restlessFrom > 0f)
            {
                bool panic = danger >= panicFrom;
                float amplitude = panic ? panicGlanceAngle : restlessGlanceAngle;
                float tempo = panic ? glanceTempo.y : glanceTempo.x;
                // -1〜1 をゆっくり行き来する。客ごとに始まりをずらす
                float wave = Mathf.PerlinNoise(_facingSeed + 31.7f, Time.time * tempo) * 2f - 1f;
                return Quaternion.AngleAxis(wave * amplitude, Vector3.up) * toCamera;
            }

            return toCamera;
        }

        /*
            帰り道の歩き方のちがい（アニメは同じ歩きのまま、モデルの姿勢だけで見せる）
              救われた客: 1歩ごとに少しはずむ（軽い足取り）
              黒客      : 前かがみで、1歩ごとに左右へゆれる（とぼとぼ歩く）
        */
        void UpdateExitPosture(bool walking, float dt)
        {
            if (_model == null) return;

            bool exiting = walking && _motion != null && _motion.IsExiting;
            bool black = _state != null && _state.IsBlack;
            if (exiting && stepLength > 0f) _stepPhase += _moveSpeed * dt / stepLength;

            float leanTarget = exiting && black ? blackLeanAngle : 0f;
            _lean = Mathf.MoveTowards(_lean, leanTarget, 30f * dt);
            if (_lean > 0.01f)
            {
                float sway = Mathf.Sin(_stepPhase * Mathf.PI) * blackSwayAngle * (_lean / Mathf.Max(0.01f, blackLeanAngle));
                _model.rotation = _yaw * Quaternion.Euler(_lean, 0f, sway);
            }

            bool bob = exiting && !black && rescuedBobHeight > 0f;
            if (bob)
            {
                _model.localPosition = _modelBaseLocalPosition + Vector3.up * (Mathf.Abs(Mathf.Sin(_stepPhase * Mathf.PI)) * rescuedBobHeight);
                _bobApplied = true;
            }
            else if (_bobApplied)
            {
                _model.localPosition = _modelBaseLocalPosition;
                _bobApplied = false;
            }
        }

        // 集団客（#93）なら、カメラの方向 toCamera を仲間の真ん中の方へ寄せる。一人客ならそのまま
        Vector3 BlendTowardGroup(Vector3 toCamera, Vector3 position)
        {
            CustomerGroup group = _groupMember != null ? _groupMember.Group : null;
            if (group == null || toCamera.sqrMagnitude < 1e-6f) return toCamera;

            Vector3 toMates = group.Centroid(position) - position;
            toMates.y = 0f;
            if (toMates.sqrMagnitude < 0.01f) return toCamera;

            // 救えてすぐは喜ぶリアクションのあいだカメラの方を向いたまま。終わったら仲間の方へ向きなおる
            if (_state != null && _state.IsExitPending && Time.time - _state.FinishedAt < rejoiceSeconds) return toCamera;

            float weight = _state != null && _state.IsExitPending
                ? groupWaitingFacing
                : Mathf.Lerp(groupFacingRange.x, groupFacingRange.y, Mathf.PerlinNoise(_facingSeed, Time.time * groupFacingTempo));
            return Vector3.Slerp(toCamera.normalized, toMates.normalized, Mathf.Clamp01(weight));
        }

        // 歩いて定位置に着いた。移動客はすぐ往復を始めるので見回さない
        void OnArrived()
        {
            if (arrivalLookSeconds <= 0f) return;
            CustomerMotion motion = _motion != null ? _motion : GetComponent<CustomerMotion>();
            if (motion != null && motion.HasPatrol) return;
            _arrivalLookStart = Time.time;
        }

        // 笑顔が伝わってきた（#56）。自分が受け取った側なら、救われた客の方を少しのあいだ見る
        void OnSmilePropagated(SmilePropagationInfo info)
        {
            if (neighbourGlanceSeconds <= 0f) return;
            if (info.Target != gameObject || info.Rescuer == null) return;
            _glanceTarget = info.Rescuer.transform;
            _glanceUntil = Time.time + neighbourGlanceSeconds;
        }

        void OnCorrect()
        {
            if (animator != null) animator.SetTrigger(CorrectId);
        }

        void OnWrong()
        {
            if (animator != null) animator.SetTrigger(WrongId);
        }

        void OnRescued()
        {
            if (animator != null) animator.SetTrigger(RescuedId);
        }
    }
}
