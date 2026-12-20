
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

        [Header("手水舎へ向かう抽選Z範囲")]
        [SerializeField] private float chouzuyaCheckMinZ = 8f;
        [SerializeField] private float chouzuyaCheckMaxZ = 10f;

        [Header("抽選地点のZ範囲")]
        [SerializeField] private float lotteryMinZ = 12f;
        [SerializeField] private float lotteryMaxZ = 15f;

        [Header("手水舎での待機")]
        [SerializeField, Min(0f)]
        private float waitMinSeconds = 2f;

        [SerializeField, Min(0f)]
        private float waitMaxSeconds = 4f;

        [Header("障害物との衝突")]
        [SerializeField] private LayerMask obstacleLayer;
        [SerializeField, Min(0f)] private float collisionPadding = 0.1f;
        [SerializeField, Min(0.1f)] private float collisionHeight = 1.0f;
        [SerializeField, Min(0.1f)] private float collisionRadius = 0.3f;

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

        [Header("集団客のPraySpot配置範囲")]
        [SerializeField]
        private float groupPraySpotRandomX = 1.0f;

        [SerializeField]
        private float groupPraySpotRandomZ = 0.5f;

        [Header("PraySpot中央の回避範囲")]
        [SerializeField]
        private float avoidCenterX = 1.2f;

        [SerializeField]
        private float avoidCenterZ = 2f;

        [Header("左右レーン・経路設定")]
        [SerializeField] private float leftLaneX = -4f;
        [SerializeField] private float rightLaneX = 4f;

        // 鳥居を通過したと判定するZ座標
        [SerializeField] private float gatePassedZ = 6f;

        // 左右に分岐するときのZ座標
        [SerializeField] private float laneChangeZ = 9f;

        // 中央を避ける範囲
        [SerializeField] private float centerAvoidHalfWidth = 2f;

        private int _laneSide = 1;
        private bool _laneSelected;

        // 移動中の経由地点
        private Vector3 _waypoint;
        private bool _useWaypoint;

        [Header("見た目の回転")]
        [SerializeField]
        private Transform visualRoot;

        [Header("灯篭の間の通過地点")]
        [SerializeField] private float lanternPassX = 0f;
        [SerializeField] private float lanternPassZ = 26.46f;

        [Header("PraySpot到着後のおみくじ移動")]
        [SerializeField]
        private Vector3 lotteryAfterPrayPosition =
    new Vector3(-8.69f, 0f, 25.5f);

        [SerializeField, Range(0f, 100f)]
        private float dangerThreshold = 50f;

        private Quaternion _visualBaseRotation;

        private bool _startRequested;

        private enum RouteState
        {
            ToLottery,
            ToLane,
            WaitingBeforeChouzuya,
            ToChouzuya,
            WaitingAtChouzuya,
            ToPraySpot,
            WaitingAtPraySpot,
            ToLotteryAfterPray,
            Finished
        }

        private RouteState _routeState;
        private bool _routeActive;
        private bool _hasFinishedRoute = false;
        private float _waitTimer;
        private float _chouzuyaStartTimer;
        private float _chouzuyaStartDuration;
        private float _waitDuration;

        private Vector3 _currentTarget;

        private bool _walking;

        private bool _lotteryDecisionMade = false;

        public bool IsWalking => _walking;
        public bool IsPaused =>
            _routeActive &&
            _routeState == RouteState.WaitingAtChouzuya;

        public Vector3 Destination => _currentTarget;

        public event System.Action Arrived;

        private bool _routePaused = false;

        private Vector3 _finalTarget;

        // Directorから受け取る、この客専用の最終配置位置
        private Vector3 _assignedDestination;
        private bool _hasAssignedDestination;

        // 障害物回避用
        private bool _isAvoidingObstacle;
        private Vector3 _avoidanceTarget;

        // PraySpotで待機しているか
        public bool IsWaitingAtPraySpot =>
            _routeActive &&
            _routeState == RouteState.WaitingAtPraySpot;

        // PraySpotからおみくじ売り場へ移動しているか
        public bool IsMovingToLotteryAfterPray =>
            _routeActive &&
            _routeState == RouteState.ToLotteryAfterPray;

        private float GetLaneX()
        {
            return _laneSide < 0 ? leftLaneX + Random.Range(-1,1) : rightLaneX + Random.Range(-1, 1);
        }

        private void SetRouteTarget(Vector3 destination)
        {
            destination.y = transform.position.y;

            _finalTarget = destination;

            // 現在位置と目的地の中間に経由地点を作る
            Vector3 middle = Vector3.Lerp(
                transform.position,
                destination,
                0.5f);

            middle.x = GetLaneX();
            middle.y = transform.position.y;

            // 中央禁止範囲に入らないようにする
            if (Mathf.Abs(middle.x) < centerAvoidHalfWidth)
            {
                middle.x = _laneSide < 0
                    ? -centerAvoidHalfWidth
                    : centerAvoidHalfWidth;
            }

            _waypoint = middle;
            _useWaypoint = true;

            _currentTarget = _waypoint;

            FaceTarget(_currentTarget);
        }

        public void SetDestination(Vector3 destination)
        {
            _assignedDestination = destination;
            _hasAssignedDestination = true;
        }

        public void SetLane(int side)
        {
            _laneSide = side < 0 ? -1 : 1;
            _laneSelected = true;
        }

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
            // 客のY座標を常に0に固定
            Vector3 position = transform.position;
            position.y = 0f;
            transform.position = position;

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

            switch (_routeState)
            {
                case RouteState.ToLottery:
                    MoveToTarget();

                    if (ReachedTarget())
                    {
                        // 鳥居を通過した後、左右のレーンへ向かう
                        _routeState = RouteState.ToLane;

                        Vector3 laneTarget = KeepCurrentHeight(lotteryPosition);
                        laneTarget.x = GetLaneX();
                        laneTarget.z = Random.Range(lotteryMinZ, lotteryMaxZ);

                        _currentTarget = laneTarget;
                        FaceTarget(_currentTarget);
                    }
                    break;

                case RouteState.ToLane:
                    MoveToTarget();

                    if (ReachedTarget())
                    {
                        DecideAtLottery();
                    }
                    break;

                case RouteState.WaitingBeforeChouzuya:
                    MoveToTarget();

                    _chouzuyaStartTimer += Time.deltaTime;

                    if (_chouzuyaStartTimer >= _chouzuyaStartDuration)
                    {
                        StartMovingToChouzuya();
                    }
                    break;

                case RouteState.ToChouzuya:
                    MoveToTarget();

                    // 移動先（手水舎）の方向を向く
                    FaceTarget(_currentTarget);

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

                    // PraySpotへの移動先を向く
                    FaceTarget(_currentTarget);

                    if (ReachedTarget())
                    {
                        FinishRoute();
                    }
                    break;

                case RouteState.WaitingAtPraySpot:
                    {
                        CustomerState customerState = GetComponent<CustomerState>();

                        if (customerState == null || customerState.IsFinished)
                            break;

                        if (!_lotteryDecisionMade &&
                            customerState.Danger > dangerThreshold)
                        {
                            _lotteryDecisionMade = true;

                            if (Random.value < 0.5f)
                            {
                                StartMovingToLotteryAfterPray();
                            }
                            else
                            {
                                if (logRoute)
                                    Debug.Log($"[Route] おみくじ売り場への移動を抽選で見送り: {name}", this);
                            }
                        }

                        break;
                    }

                case RouteState.ToLotteryAfterPray:
                    MoveToTarget();

                    // おみくじ売り場の方向を向く
                    FaceTarget(_currentTarget);

                    if (ReachedTarget())
                    {
                        _routeState = RouteState.Finished;
                        _routeActive = false;
                        _walking = false;

                        if (logRoute)
                            Debug.Log($"[Route] おみくじ売り場に到着: {name}", this);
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

            // 鳥居の手前から、中央を通って奥へ進む
            Vector3 target = KeepCurrentHeight(lotteryPosition);
            target.x = transform.position.x;
            target.z = gatePassedZ;

            _currentTarget = target;
            FaceTarget(_currentTarget);

            if (logRoute)
                Debug.Log($"[Route] 鳥居通過開始: {name}", this);
        }

        /// <summary>
        /// 抽選場所に到着したときの分岐処理。
        /// </summary>
        private void DecideAtLottery()
        {
            // 集団客なら手水舎を無視してPraySpotへ
            CustomerState customerState = GetComponent<CustomerState>();

            if (customerState != null && customerState.IsGroupCustomer)
            {
                StartMovingToPraySpot();
                return;
            }

            // 通常客は50%で手水舎へ
            if (Random.value < 0.5f)
            {
                _routeState = RouteState.WaitingBeforeChouzuya;

                _chouzuyaStartTimer = 0f;
                _chouzuyaStartDuration = Random.Range(0f, 1.5f);

                // 待機中も歩き続ける
                _walking = true;

                // 現在の進行方向を維持するため、目的地は変更しない
            }
            else
            {
                StartMovingToPraySpot();
            }
        }

        /// <summary>
        /// 手水舎への移動を開始する。
        /// </summary>
        private void StartMovingToChouzuya()
        {
            _routeState = RouteState.ToChouzuya;

            _currentTarget = GetRandomPosition(
                chouzuyaPosition,
                chouzuyaRandomX,
                chouzuyaRandomZ);

            _walking = true;

            // 手水舎の方向を向く
            FaceTarget(_currentTarget);
            RotateVisual(-90f);
        }

        /// <summary>
        /// PraySpot到着後、危険度が上がった客をおみくじ売り場へ移動させる。
        /// </summary>
        private void StartMovingToLotteryAfterPray()
        {
            _routeState = RouteState.ToLotteryAfterPray;

            _finalTarget = lotteryAfterPrayPosition;
            _finalTarget.z += Random.Range(-1f, 4f);
            _finalTarget.y = transform.position.y;

            // 灯篭の間を経由する
            _waypoint = new Vector3(
                lanternPassX,
                transform.position.y,
                lanternPassZ
            );

            _useWaypoint = true;
            _isAvoidingObstacle = false;

            _currentTarget = _waypoint;

            _walking = true;

            FaceTarget(_currentTarget);

            if (logRoute)
            {
                Debug.Log(
                    $"[Route] 危険度が{dangerThreshold}を超えたため、おみくじ売り場へ移動: {name}",
                    this);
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

            _finalTarget = _hasAssignedDestination
                           ? _assignedDestination
                           : praySpotPosition;

            _finalTarget.z += 2f;

            // 灯篭の中央を通る中継地点
            _waypoint = new Vector3(
                lanternPassX,
                transform.position.y,
                lanternPassZ
            );

            _useWaypoint = true;
            _currentTarget = _waypoint;

            // PraySpotへ向かう
            FaceTarget(_currentTarget);
        }

        /// <summary>
        /// 現在の目的地へ移動する。
        /// </summary>
        private void MoveToTarget()
        {
            Vector3 current = transform.position;
            current.y = 0f;

            // 通常時は本来の目的地、回避中は一時的な目的地へ向かう
            Vector3 target = _isAvoidingObstacle
                ? _avoidanceTarget
                : _currentTarget;

            target.y = current.y;

            Vector3 direction = target - current;
            direction.y = 0f;

            float moveDistance = routeSpeed * Time.deltaTime;

            if (direction.sqrMagnitude > 0.0001f)
            {
                direction.Normalize();

                Vector3 bottom = transform.position
                               + Vector3.up * collisionRadius;

                Vector3 top = transform.position
                            + Vector3.up * Mathf.Max(
                                collisionRadius,
                                collisionHeight - collisionRadius);

                // 回避中でなければ、障害物を検知して迂回先を設定
                if (!_isAvoidingObstacle &&
                    Physics.CapsuleCast(
                        bottom,
                        top,
                        collisionRadius,
                        direction,
                        out RaycastHit hit,
                        moveDistance + collisionPadding,
                        obstacleLayer,
                        QueryTriggerInteraction.Ignore))
                {
                    Debug.Log(
        $"[MoveBlock] {name} blocked by {hit.collider.name}",
        hit.collider
    );
                    CreateAvoidanceTarget(hit, direction);
                }

                // 回避先、または通常の目的地へ移動
                if (_isAvoidingObstacle)
                {
                    target = _avoidanceTarget;
                    target.y = current.y;

                    direction = target - current;
                    direction.y = 0f;

                    if (direction.sqrMagnitude > 0.0001f)
                    {
                        direction.Normalize();

                        // 回避先への移動も障害物判定する
                        if (Physics.CapsuleCast(
                            bottom,
                            top,
                            collisionRadius,
                            direction,
                            out RaycastHit avoidHit,
                            moveDistance,
                            obstacleLayer,
                            QueryTriggerInteraction.Ignore))
                        {
                            moveDistance = Mathf.Max(
                                0f,
                                avoidHit.distance - collisionPadding);
                        }

                        transform.position += direction * moveDistance;
                    }
                }
                else
                {
                    transform.position += direction * moveDistance;
                }
            }

            _walking = true;

            // 回避先に到着したら通常ルートへ戻る
            if (_isAvoidingObstacle)
            {
                if (Vector3.Distance(
                    transform.position,
                    _avoidanceTarget) <= arrivalDistance)
                {
                    _isAvoidingObstacle = false;
                    FaceTarget(_currentTarget);
                }

                return;
            }

            // 既存の経由地点処理
            if (_useWaypoint)
            {
                Vector3 waypointPosition = transform.position;
                waypointPosition.y = 0f;

                Vector3 waypoint = _waypoint;
                waypoint.y = 0f;

                if (Vector3.Distance(waypointPosition, waypoint) <= arrivalDistance)
                {
                    _useWaypoint = false;
                    _currentTarget = _finalTarget;

                    // 次の目的地（おみくじ売り場）の方向を向く
                    FaceTarget(_currentTarget);
                }
            }
        }

        private void CreateAvoidanceTarget(
    RaycastHit hit,
    Vector3 forward)
        {
            Vector3 right = Vector3.Cross(
                Vector3.up,
                forward).normalized;

            Bounds bounds = hit.collider.bounds;

            Vector3 extents = bounds.extents;

            float forwardExtent =
                Mathf.Abs(forward.x) * extents.x +
                Mathf.Abs(forward.z) * extents.z;

            float sideExtent =
                Mathf.Abs(right.x) * extents.x +
                Mathf.Abs(right.z) * extents.z;

            float sideDistance =
                sideExtent + collisionRadius + collisionPadding;

            float forwardDistance =
                forwardExtent + collisionRadius + collisionPadding;

            Vector3 center = bounds.center;
            center.y = transform.position.y;

            Vector3 leftTarget =
                center - right * sideDistance
                + forward * forwardDistance;

            Vector3 rightTarget =
                center + right * sideDistance
                + forward * forwardDistance;

            // 左右の候補地点まで障害物がないか確認
            bool leftBlocked = IsPathBlocked(leftTarget);
            bool rightBlocked = IsPathBlocked(rightTarget);

            if (leftBlocked && rightBlocked)
            {
                if (logRoute)
                {
                    Debug.Log(
                        $"[Route] 左右の迂回先が塞がれています: {name}",
                        this);
                }

                return;
            }

            if (!leftBlocked && !rightBlocked)
            {
                float leftDistance =
                    Vector3.Distance(transform.position, leftTarget);

                float rightDistance =
                    Vector3.Distance(transform.position, rightTarget);

                _avoidanceTarget =
                    leftDistance < rightDistance
                    ? leftTarget
                    : rightTarget;
            }
            else
            {
                _avoidanceTarget = leftBlocked
                    ? rightTarget
                    : leftTarget;
            }

            _isAvoidingObstacle = true;

            FaceTarget(_avoidanceTarget);

            if (logRoute)
            {
                Debug.Log(
                    $"[Route] 障害物を回避: {name} / {_avoidanceTarget}",
                    this);
            }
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

            // ここではルートを終了せず、PraySpotで危険度を監視する
            _routeState = RouteState.WaitingAtPraySpot;
            _routeActive = true;
            _walking = false;

            if (logRoute)
                Debug.Log($"[Route] PraySpot到着・危険度の監視開始: {name}", this);

            CustomerState customerState = GetComponent<CustomerState>();

            if (customerState != null)
            {
                customerState.Arrive();
            }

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
            /*
                定位置にすぐ置いた客（段階学習の客・最初から置く客）は、もう着いている扱いにする
                ここで予約を消しておかないと、Start() の BeginTriggerRoute が「ルート開始」を予約して、
                チュートリアルが終わって GlobalRoutePaused が外れた瞬間に鳥居まで歩いて戻ってしまう
            */
            _hasFinishedRoute = true;
            _startRequested = false;
            _isAvoidingObstacle = false;
            _useWaypoint = false;

            _routeActive = false;
            _walking = false;
            _routeState = RouteState.Finished;
            transform.position = position;
            _currentTarget = position;
        }

        private Vector3 GetRandomPosition(Vector3 center,float randomX,float randomZ,bool avoidCenter = false)
        {
            Vector3 result = center;

            // 最大20回まで抽選
            for (int i = 0; i < 20; i++)
            {
                result.x = center.x + Random.Range(-randomX, randomX);
                result.z = center.z + Random.Range(-randomZ, randomZ);

                if (!avoidCenter)
                    break;

                // 中央の回避範囲に入っていなければ採用
                bool insideCenter =
                    Mathf.Abs(result.x - center.x) < avoidCenterX &&
                    Mathf.Abs(result.z - center.z) < avoidCenterZ;

                if (!insideCenter)
                    break;
            }

            result.y = transform.position.y;

            return result;
        }

        private void RotateVisual(float angle)
        {
            if (visualRoot == null)
                return;

            visualRoot.localRotation =
                _visualBaseRotation * Quaternion.Euler(0f, angle, 0f);
        }

        private bool IsPathBlocked(Vector3 target)
        {
            Vector3 direction = target - transform.position;
            direction.y = 0f;

            float distance = direction.magnitude;

            if (distance <= 0.01f)
                return false;

            direction.Normalize();

            Vector3 bottom = transform.position
                           + Vector3.up * collisionRadius;

            Vector3 top = transform.position
                        + Vector3.up * Mathf.Max(
                            collisionRadius,
                            collisionHeight - collisionRadius);

            return Physics.CapsuleCast(
                bottom,
                top,
                collisionRadius,
                direction,
                distance,
                obstacleLayer,
                QueryTriggerInteraction.Ignore);
        }
    }
}
