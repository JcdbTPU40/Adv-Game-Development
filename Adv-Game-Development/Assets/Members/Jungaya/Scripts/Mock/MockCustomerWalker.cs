using UnityEngine;

namespace Toufuku.Rescue.Mock
{
    /*
        視認性モック（#44）で「鳥居 → 定位置」まで歩かせるクラス。補充のテンポを見るための、いちばんシンプルなもの

        ・位置をなめらかにつなぐだけ。回転はさわらない（本番の演出のコンポーネントとぶつからないように）
        ・かかる時間と動きのカーブは MockCrowdDirector から渡されて、Inspector で調整できる

        ※ 検証用の使い捨て。Mock/ フォルダごと消せる
    */
    public class MockCustomerWalker : MonoBehaviour
    {
        private Vector3 _from;
        private Vector3 _to;
        private float _duration;
        private float _elapsed;
        private AnimationCurve _ease;
        private bool _walking;
        // #93: とちゅうで立ち止まる場所（歩く時間の割合 0〜1）と長さ（秒）。長さが 0 なら止まらない
        private float _pauseAt;
        private float _pauseSeconds;
        private float _pauseElapsed;
        // 道の横へのふくらみ（m。プラスなら進む向きの右へ）と、その横向き。出発と到着の位置は変えないで、とちゅうだけ弓なりにする
        private float _curve;
        private Vector3 _side;

        // 歩いている途中かどうか（立ち止まっている間もふくむ）。Director はこれを見て「定位置に着いた人数」を数える
        public bool IsWalking => _walking;

        // #93: 参道のとちゅうで立ち止まって見回している間か
        public bool IsPaused => _walking && _pauseSeconds > 0f && _pauseElapsed < _pauseSeconds
                                && _duration > 0.0001f && _elapsed >= _duration * _pauseAt;

        // この客が最後に着く定位置
        public Vector3 Destination => _to;

        // 歩いて定位置に着いたときに呼ばれる（SnapTo では呼ばれない）。#62 の移動客はここから往復を始める
        public event System.Action Arrived;

        private enum RouteState
        {
            Straight,           // 最初の直進
            ToChouzuya,         // Chouzuyaへ向かう
            WaitingAtChouzuya,  // Chouzuyaで待機
            ReturningLottery,   // Lotteryへ戻る
            ToPraySpot,         // PraySpotへ向かう
            Finished,           // 終了
            StraightPastLottery // 右折しなかった客
        }

        [Header("Triggerルート移動")]
        [SerializeField] private float routeSpeed = 1.5f;
        [SerializeField] private float waitMinSeconds = 2f;
        [SerializeField] private float waitMaxSeconds = 4f;

        private RouteState _routeState;
        private Transform _lottery;
        private Transform _chouzuya;
        private Transform _praySpot;

        private Vector3 _rightDirection;
        private float _waitTimer;
        private float _waitDuration;
        private bool _triggerRouteActive;

        private void Update()
        {
            if (_triggerRouteActive)
            {
                UpdateTriggerRoute();
                return;
            }

            if (!_walking) return;

            // #93: 立ち止まる場所に着いたら、決めた秒数だけその場で待つ（位置は止まる場所のまま）
            if (IsPaused)
            {
                _pauseElapsed += Time.deltaTime;
                return;
            }

            _elapsed += Time.deltaTime;
            // 止まる場所を1フレームでとびこえないように、止まる前はそこまでにおさえる
            if (_pauseSeconds > 0f && _pauseElapsed < _pauseSeconds)
                _elapsed = Mathf.Min(_elapsed, _duration * _pauseAt);
            float t = _duration > 0.0001f ? Mathf.Clamp01(_elapsed / _duration) : 1f;
            float eased = _ease != null ? _ease.Evaluate(t) : t;

            Vector3 p = Vector3.LerpUnclamped(_from, _to, eased);
            // まん中でいちばんふくらんで、出発と到着では 0 にもどる
            if (_curve != 0f) p += _side * (Mathf.Sin(Mathf.Clamp01(eased) * Mathf.PI) * _curve);
            transform.position = p;

            if (t >= 1f)
            {
                transform.position = _to;
                _walking = false;
                Arrived?.Invoke();
            }
        }

        /*
            鳥居の位置から定位置に歩き始める
            pauseAt / pauseSeconds: #93 とちゅうで立ち止まって見回す場所（歩く時間の割合 0〜1）と長さ（秒）。0 秒なら止まらない
              集団客は同じ値を全員に渡して、そろって止まる
            curve: 道の横へのふくらみ（m）。プラスなら進む向きの右へ、マイナスなら左へ弓なりに歩く。0 ならまっすぐ
        */
        public void Begin(Vector3 from, Vector3 to, float duration, AnimationCurve ease, float pauseAt = 0f, float pauseSeconds = 0f, float curve = 0f)
        {
            _from = from;
            _to = to;
            _duration = Mathf.Max(0f, duration);
            _ease = ease;
            _elapsed = 0f;
            _pauseAt = Mathf.Clamp01(pauseAt);
            _pauseSeconds = Mathf.Max(0f, pauseSeconds);
            _pauseElapsed = 0f;
            _walking = _duration > 0.0001f;

            Vector3 along = to - from;
            along.y = 0f;
            _side = along.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, along.normalized) : Vector3.zero;
            _curve = curve;

            transform.position = _walking ? from : to;
        }

        // 歩くのをとばして、すぐ定位置に置く（始めにまとめてならべる用）
        public void SnapTo(Vector3 position)
        {
            _from = position;
            _to = position;
            _elapsed = 0f;
            _duration = 0f;
            _pauseSeconds = 0f;
            _curve = 0f;
            _walking = false;
            transform.position = position;
        }

        public void BeginTriggerRoute()
        {
            GameObject lotteryObject = GameObject.Find("Chouzuyalottery");
            GameObject chouzuyaObject = GameObject.Find("Chouzuya");
            GameObject prayObject = GameObject.Find("PraySpot");

            if (lotteryObject == null ||
                chouzuyaObject == null ||
                prayObject == null)
            {
                Debug.LogError("必要なTriggerが見つかりません。");
                return;
            }

            _lottery = lotteryObject.transform;
            _chouzuya = chouzuyaObject.transform;
            _praySpot = prayObject.transform;

            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();

            _rightDirection = Vector3.Cross(Vector3.up, forward).normalized;

            _routeState = RouteState.Straight;
            _triggerRouteActive = true;
            _walking = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!_triggerRouteActive)
                return;

            // Chouzuyalotteryに触れた
            if (_routeState == RouteState.Straight &&
                IsSameTrigger(other, _lottery))
            {
                // 50%の確率で右折
                if (Random.value < 0.5f)
                {
                    _routeState = RouteState.ToChouzuya;
                    SetDirection(_rightDirection);
                }
                else
                {
                    // 右折しない場合はそのまま直進
                    _routeState = RouteState.StraightPastLottery;
                }
            }

            // Chouzuyaに触れた
            else if (_routeState == RouteState.ToChouzuya &&
                     IsSameTrigger(other, _chouzuya))
            {
                _routeState = RouteState.WaitingAtChouzuya;
                _waitTimer = 0f;
                _waitDuration = Random.Range(waitMinSeconds, waitMaxSeconds);
                _walking = false;
            }

            // PraySpotに触れた
            else if (_routeState == RouteState.ToPraySpot &&
                     IsSameTrigger(other, _praySpot))
            {
                _routeState = RouteState.Finished;
                _triggerRouteActive = false;
                _walking = false;
            }
        }

        private bool IsSameTrigger(Collider other, Transform target)
        {
            return target != null &&
                   (other.transform == target ||
                    other.transform.IsChildOf(target));
        }

        private void SetDirection(Vector3 direction)
        {
            direction.y = 0f;
            direction.Normalize();

            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direction);
        }

        private void UpdateTriggerRoute()
        {
            switch (_routeState)
            {
                case RouteState.Straight:
                case RouteState.ToChouzuya:
                case RouteState.StraightPastLottery:
                case RouteState.ToPraySpot:

                    transform.position +=
                        transform.forward * routeSpeed * Time.deltaTime;

                    _walking = true;
                    break;

                case RouteState.WaitingAtChouzuya:

                    _waitTimer += Time.deltaTime;

                    if (_waitTimer >= _waitDuration)
                    {
                        _routeState = RouteState.ReturningLottery;
                        _walking = true;
                    }

                    break;

                case RouteState.ReturningLottery:

                    Vector3 target = _lottery.position;
                    target.y = transform.position.y;

                    transform.position = Vector3.MoveTowards(
                        transform.position,
                        target,
                        routeSpeed * Time.deltaTime
                    );

                    if (Vector3.Distance(transform.position, target) < 0.15f)
                    {
                        // Lotteryまで戻ったら右を向いて再出発
                        _routeState = RouteState.ToPraySpot;
                        SetDirection(_rightDirection);
                    }

                    break;

                case RouteState.Finished:
                    _walking = false;
                    break;
            }
        }
    }
}
