
using UnityEngine;

namespace Toufuku.Rescue.Mock
{
    public class MockCustomerWalker_Route : MonoBehaviour
    {
        [Header("移動設定")]
        [SerializeField, Min(0.05f)]
        private float routeSpeed = 1.5f;

        [SerializeField, Min(0.01f)]
        private float arrivalDistance = 0.25f;

        [Header("シーン上のルート座標")]
        [SerializeField]
        private Vector3 lotteryPosition =
            new Vector3(-0.09f, 1f, 14.06f);

        [SerializeField]
        private Vector3 chouzuyaPosition =
            new Vector3(5.76f, 1f, 14.31f);

        [SerializeField]
        private Vector3 praySpotPosition =
            new Vector3(-0.09f, 1f, 35.61f);

        [Header("手水舎での待機")]
        [SerializeField, Min(0f)]
        private float waitMinSeconds = 2f;

        [SerializeField, Min(0f)]
        private float waitMaxSeconds = 4f;

        [Header("開始設定")]
        [SerializeField]
        private bool startAutomatically = true;

        [SerializeField]
        private bool logRoute = false;

        // 全お客さん共通の移動停止フラグ
        public static bool GlobalRoutePaused = false;

        [Header("移動位置のばらつき")]
        [SerializeField]
        private float chouzuyaRandomX = 1.5f;

        [SerializeField]
        private float chouzuyaRandomZ = 1.0f;

        [SerializeField]
        private float praySpotRandomX = 4.0f;

        [SerializeField]
        private float praySpotRandomZ = 2.0f;

        [Header("見た目の回転")]
        [SerializeField]
        private Transform visualRoot;

        private Quaternion _visualBaseRotation;

        private bool _startRequested;

        private enum RouteState
        {
            ToLottery,
            ToChouzuya,
            WaitingAtChouzuya,
            ToPraySpot,
            Finished
        }

        private RouteState _routeState;
        private bool _routeActive;
        private bool _hasFinishedRoute = false;
        private float _waitTimer;
        private float _waitDuration;

        private Vector3 _currentTarget;

        private bool _walking;

        public bool IsWalking => _walking;
        public bool IsPaused =>
            _routeActive &&
            _routeState == RouteState.WaitingAtChouzuya;

        public Vector3 Destination => _currentTarget;

        public event System.Action Arrived;

        private bool _routePaused = false;

        public void PauseRoute()
        {
            _routePaused = true;
            _walking = false;
        }

        private void Awake()
        {
            if (visualRoot != null)
            {
                _visualBaseRotation = visualRoot.localRotation;
            }
        }

        private void Start()
        {
            if (startAutomatically)
            {
                BeginTriggerRoute();
            }
        }

        private void Update()
        {
            if (_routePaused)
            {
                _walking = false;
                return;
            }

            if (GlobalRoutePaused)
            {
                _walking = false;
                return;
            }

            // 停止解除後、開始待ちだった客のルートを開始
            if (_startRequested && !_routeActive)
            {
                StartRoute();
            }

            if (!_routeActive)
                return;

            // 以下は既存のswitch処理をそのまま残す

            switch (_routeState)
            {
                case RouteState.ToLottery:
                    MoveToTarget();

                    if (ReachedTarget())
                    {
                        DecideAtLottery();
                    }
                    break;

                case RouteState.ToChouzuya:
                    MoveToTarget();

                    if (ReachedTarget())
                    {
                        BeginChouzuyaWait();
                    }
                    break;

                case RouteState.WaitingAtChouzuya:
                    _waitTimer += Time.deltaTime;

                    if (_waitTimer >= _waitDuration)
                    {
                        StartMovingToPraySpot();
                    }
                    break;

                case RouteState.ToPraySpot:
                    MoveToTarget();

                    if (ReachedTarget())
                    {
                        FinishRoute();
                    }
                    break;

                case RouteState.Finished:
                    _walking = false;
                    break;
            }
        }

        /// <summary>
        /// 座標を使った巡回ルートを開始する。
        /// </summary>
        public void BeginTriggerRoute()
        {
            // 一度PraySpotに到着した客は再開しない
            if (_hasFinishedRoute)
                return;

            _startRequested = true;

            if (GlobalRoutePaused)
                return;

            StartRoute();
        }

        private void StartRoute()
        {
            if (_routeActive || _hasFinishedRoute)
                return;

            _startRequested = false;

            _routeState = RouteState.ToLottery;
            _routeActive = true;
            _walking = true;

            _currentTarget = KeepCurrentHeight(lotteryPosition);

            FaceTarget(_currentTarget);

            if (logRoute)
                Debug.Log($"[Route] 抽選場所へ移動開始: {name}", this);
        }

        /// <summary>
        /// 抽選場所に到着したときの分岐処理。
        /// </summary>
        private void DecideAtLottery()
        {
            if (Random.value < 0.5f)
            {
                // 50%で手水舎へ向かう
                _routeState = RouteState.ToChouzuya;
                _currentTarget = GetRandomPosition(
    chouzuyaPosition,
    chouzuyaRandomX,
    chouzuyaRandomZ);

                FaceTarget(_currentTarget);

                // 見た目だけ-90度
                RotateVisual(-90f);

                if (logRoute)
                    Debug.Log($"[Route] 手水舎へ分岐: {name}", this);
            }
            else
            {
                // 50%で直接お祈り場所へ向かう
                StartMovingToPraySpot();

                if (logRoute)
                    Debug.Log($"[Route] 直進ルート: {name}", this);
            }
        }

        /// <summary>
        /// 手水舎に到着したときの待機処理。
        /// </summary>
        private void BeginChouzuyaWait()
        {
            _routeState = RouteState.WaitingAtChouzuya;

            _waitTimer = 0f;

            _waitDuration = Random.Range(
                Mathf.Min(waitMinSeconds, waitMaxSeconds),
                Mathf.Max(waitMinSeconds, waitMaxSeconds));

            _walking = false;

            if (logRoute)
                Debug.Log(
                    $"[Route] 手水舎で {_waitDuration:0.0} 秒待機: {name}",
                    this);
        }

        /// <summary>
        /// お祈り場所への移動を開始する。
        /// </summary>
        private void StartMovingToPraySpot()
        {
            _routeState = RouteState.ToPraySpot;
            _currentTarget = GetRandomPosition(
        praySpotPosition,
        praySpotRandomX,
        praySpotRandomZ);

            _walking = true;

            FaceTarget(_currentTarget);

            // 手水舎から戻る際は見た目だけ+90度
            RotateVisual(90f);

            if (logRoute)
                Debug.Log($"[Route] PraySpotへ移動開始: {name}", this);
        }

        /// <summary>
        /// 現在の目的地へ移動する。
        /// </summary>
        private void MoveToTarget()
        {
            Vector3 nextPosition = Vector3.MoveTowards(
                transform.position,
                _currentTarget,
                routeSpeed * Time.deltaTime);

            transform.position = nextPosition;
            _walking = true;
        }

        /// <summary>
        /// 目的地に到着したか判定する。
        /// </summary>
        private bool ReachedTarget()
        {
            Vector3 current = transform.position;
            Vector3 target = _currentTarget;

            current.y = 0f;
            target.y = 0f;

            return Vector3.Distance(current, target)
                   <= arrivalDistance;
        }

        /// <summary>
        /// 移動先の方向を向く。
        /// </summary>
        private void FaceTarget(Vector3 target)
        {
            Vector3 direction = target - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude > 0.0001f)
            {
                transform.rotation =
                    Quaternion.LookRotation(direction.normalized);
            }
        }

        /// <summary>
        /// 現在の高さを維持した目的地を返す。
        /// </summary>
        private Vector3 KeepCurrentHeight(Vector3 target)
        {
            target.y = transform.position.y;
            return target;
        }

        /// <summary>
        /// PraySpot到着後の終了処理。
        /// </summary>
        private void FinishRoute()
        {
            if (_hasFinishedRoute)
                return;

            _hasFinishedRoute = true;
            _startRequested = false;

            _routeState = RouteState.Finished;
            _routeActive = false;
            _walking = false;

            if (logRoute)
                Debug.Log($"[Route] PraySpot到着・停止: {name}", this);

            Arrived?.Invoke();
        }

        // 既存コードとの互換用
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
            _walking = false;

            transform.position = from;
            _currentTarget = to;

            routeSpeed = duration > 0.001f
                ? Vector3.Distance(from, to) / duration
                : routeSpeed;

            BeginTriggerRoute();
        }

        public void SnapTo(Vector3 position)
        {
            _routeActive = false;
            _walking = false;
            _routeState = RouteState.Finished;
            transform.position = position;
            _currentTarget = position;
        }

        private Vector3 GetRandomPosition(Vector3 center,float randomX,float randomZ)
        {
            center.x += Random.Range(-randomX, randomX);
            center.z += Random.Range(-randomZ, randomZ);

            center.y = transform.position.y;

            return center;
        }

        private void RotateVisual(float angle)
        {
            if (visualRoot == null)
                return;

            visualRoot.localRotation =
                _visualBaseRotation * Quaternion.Euler(0f, angle, 0f);
        }
    }
}
