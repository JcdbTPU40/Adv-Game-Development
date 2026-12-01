using UnityEngine;

namespace Toufuku.Rescue.Mock
{
    /*
        客の巡回ルート:
        1. 初期向きへ直進
        2. Chouzuyalottery に触れたら 50% で右折して Chouzuya へ
           右折しなかった場合はそのまま PraySpot へ
        3. Chouzuya で数秒待機
        4. Chouzuyalottery まで戻り、戻ってきた向きから右折
        5. PraySpot に触れたら停止

        既存の Begin / SnapTo による移動も残している。
        巡回ルートを使う場合は BeginTriggerRoute() を呼ぶ。
    */
    public class MockCustomerWalker_Route : MonoBehaviour
    {
        private Vector3 _from;
        private Vector3 _to;
        private float _duration;
        private float _elapsed;
        private AnimationCurve _ease;
        private bool _walking;

        private float _pauseAt;
        private float _pauseSeconds;
        private float _pauseElapsed;
        private float _curve;
        private Vector3 _side;

        public bool IsWalking => _walking;
        public bool IsPaused =>
            (_walking && _pauseSeconds > 0f && _pauseElapsed < _pauseSeconds
             && _duration > 0.0001f && _elapsed >= _duration * _pauseAt)
            || (_routeActive && _routeState == RouteState.WaitingAtChouzuya);

        public Vector3 Destination => _to;
        public event System.Action Arrived;

        [Header("Trigger巡回ルート")]
        [SerializeField, Min(0.05f)]
        private float routeSpeed = 1.5f;

        [SerializeField, Min(0f)]
        private float waitMinSeconds = 2f;

        [SerializeField, Min(0f)]
        private float waitMaxSeconds = 4f;

        [SerializeField]
        private bool logRoute = false;

        private enum RouteState
        {
            Straight,
            ToChouzuya,
            WaitingAtChouzuya,
            ReturningLottery,
            ToPraySpot,
            Finished
        }

        private RouteState _routeState;
        private bool _routeActive;
        private Transform _lottery;
        private Transform _chouzuya;
        private Transform _praySpot;
        private float _waitTimer;
        private float _waitDuration;

        private void Update()
        {
            if (_routeActive)
            {
                UpdateTriggerRoute();
                return;
            }

            if (!_walking) return;

            if (IsPaused)
            {
                _pauseElapsed += Time.deltaTime;
                return;
            }

            _elapsed += Time.deltaTime;
            if (_pauseSeconds > 0f && _pauseElapsed < _pauseSeconds)
                _elapsed = Mathf.Min(_elapsed, _duration * _pauseAt);

            float t = _duration > 0.0001f ? Mathf.Clamp01(_elapsed / _duration) : 1f;
            float eased = _ease != null ? _ease.Evaluate(t) : t;

            Vector3 p = Vector3.LerpUnclamped(_from, _to, eased);
            if (_curve != 0f)
                p += _side * (Mathf.Sin(Mathf.Clamp01(eased) * Mathf.PI) * _curve);

            transform.position = p;

            if (t >= 1f)
            {
                transform.position = _to;
                _walking = false;
                Arrived?.Invoke();
            }
        }

        /// <summary>
        /// Triggerを使った巡回ルートを開始する。
        /// 客の初期向き(transform.forward)が最初の直進方向になる。
        /// </summary>
        public void BeginTriggerRoute()
        {
            Debug.Log("BeginTriggerRouteが呼ばれました！", this);
            GameObject lotteryObject = GameObject.Find("Chouzuyalottery");
            GameObject chouzuyaObject = GameObject.Find("Chouzuya");
            GameObject prayObject = GameObject.Find("PraySpot");

            if (lotteryObject == null || chouzuyaObject == null || prayObject == null)
            {
                Debug.LogError(
                    "[MockCustomerWalker] Chouzuyalottery / Chouzuya / PraySpot のいずれかが見つかりません。",
                    this);
                _routeActive = false;
                _walking = false;
                return;
            }

            _lottery = lotteryObject.transform;
            _chouzuya = chouzuyaObject.transform;
            _praySpot = prayObject.transform;

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;

            SetDirection(forward.normalized);

            _routeState = RouteState.Straight;
            _routeActive = true;
            _walking = true;
            _waitTimer = 0f;

            if (logRoute)
                Debug.Log($"[MockCustomerWalker] 巡回開始: {name}", this);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!_routeActive || other == null) return;

            if (_routeState == RouteState.Straight &&
                IsTargetTrigger(other, _lottery))
            {
                // Lotteryに初めて触れたときだけ、50%で手水舎へ右折する。
                if (Random.value < 0.5f)
                {
                    _routeState = RouteState.ToChouzuya;

                    // 手水舎の位置を直接向く
                    Vector3 direction = _chouzuya.position - transform.position;
                    direction.y = 0f;

                    SetDirection(direction);

                    if (logRoute)
                        Debug.Log($"右折してChouzuyaへ: {name}", this);
                }
                else
                {
                    _routeState = RouteState.ToPraySpot;

                    if (logRoute)
                        Debug.Log($"直進してPraySpotへ: {name}", this);
                }
            }
            else if (_routeState == RouteState.ToChouzuya &&
                     IsTargetTrigger(other, _chouzuya))
            {
                _routeState = RouteState.WaitingAtChouzuya;
                _waitTimer = 0f;
                _waitDuration = Random.Range(
                    Mathf.Min(waitMinSeconds, waitMaxSeconds),
                    Mathf.Max(waitMinSeconds, waitMaxSeconds));

                _walking = true;

                if (logRoute)
                    Debug.Log($"[MockCustomerWalker] Chouzuyaで {_waitDuration:0.0} 秒待機: {name}", this);
            }
            else if (_routeState == RouteState.ToPraySpot &&
                     IsTargetTrigger(other, _praySpot))
            {
                FinishRoute();
            }
        }

        private void UpdateTriggerRoute()
        {
            switch (_routeState)
            {
                case RouteState.Straight:
                case RouteState.ToChouzuya:
                case RouteState.ToPraySpot:
                    MoveForward();
                    break;

                case RouteState.WaitingAtChouzuya:
                    _waitTimer += Time.deltaTime;
                    if (_waitTimer >= _waitDuration)
                    {
                        _routeState = RouteState.ReturningLottery;

                        if (logRoute)
                            Debug.Log($"[MockCustomerWalker] Lotteryへ戻ります: {name}", this);
                    }
                    break;

                case RouteState.ReturningLottery:
                    ReturnToLottery();
                    break;

                case RouteState.Finished:
                    _walking = false;
                    break;
            }
        }

        private void MoveForward()
        {
            transform.position += transform.forward * routeSpeed * Time.deltaTime;
            _walking = true;
        }

        private void ReturnToLottery()
        {
            if (_lottery == null)
            {
                FinishRoute();
                return;
            }

            Vector3 target = _lottery.position;
            target.y = transform.position.y;

            Vector3 returnDirection = target - transform.position;
            returnDirection.y = 0f;

            transform.position = Vector3.MoveTowards(
                transform.position,
                target,
                routeSpeed * Time.deltaTime);

            if (returnDirection.sqrMagnitude <= 0.15f * 0.15f ||
                Vector3.Distance(transform.position, target) <= 0.15f)
            {
                // ChouzuyaからLotteryへ戻ってきた方向を基準に右折する。
                // シーン配置では -X 方向から戻り、右折すると +Z 方向になる。
                if (returnDirection.sqrMagnitude > 0.0001f)
                    SetDirection(returnDirection.normalized);

                TurnRightFromCurrentDirection();
                _routeState = RouteState.ToPraySpot;

                if (logRoute)
                    Debug.Log($"[MockCustomerWalker] Lotteryから右折してPraySpotへ: {name}", this);
            }

            _walking = true;
        }

        private void TurnRightFromCurrentDirection()
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            SetDirection(right);
        }

        private void SetDirection(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction.normalized);
        }

        private bool IsTargetTrigger(Collider other, Transform target)
        {
            if (target == null) return false;

            Transform hit = other.transform;
            return hit == target || hit.IsChildOf(target);
        }

        private void FinishRoute()
        {
            _routeState = RouteState.Finished;
            _routeActive = false;
            _walking = false;

            if (logRoute)
                Debug.Log($"[MockCustomerWalker] PraySpot到着・停止: {name}", this);

            Arrived?.Invoke();
        }

        public void Begin(
            Vector3 from,
            Vector3 to,
            float duration,
            AnimationCurve ease,
            float pauseAt = 0f,
            float pauseSeconds = 0f,
            float curve = 0f)
        {
            _routeActive = false;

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
            _side = along.sqrMagnitude > 0.0001f
                ? Vector3.Cross(Vector3.up, along.normalized)
                : Vector3.zero;

            _curve = curve;
            transform.position = _walking ? from : to;
        }

        public void SnapTo(Vector3 position)
        {
            _routeActive = false;
            _from = position;
            _to = position;
            _elapsed = 0f;
            _duration = 0f;
            _pauseSeconds = 0f;
            _curve = 0f;
            _walking = false;
            transform.position = position;
        }
    }
}
