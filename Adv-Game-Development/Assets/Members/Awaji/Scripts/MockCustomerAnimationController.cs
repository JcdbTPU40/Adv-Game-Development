
using UnityEngine;
using Toufuku.Rescue;

namespace Toufuku.Rescue.Mock
{
    [DisallowMultipleComponent]
    public class MockCustomerAnimationController : MonoBehaviour
    {
        [Header("参照")]
        [SerializeField]
        private MockCustomerWalker_Route walker;

        [SerializeField]
        private CustomerState customerState;

        [SerializeField]
        private Animator animator;

        [Header("Animator設定")]
        [SerializeField]
        private string waitParameter = "Wait";

        private int _waitHash;
        private bool _lastWait;

        private void Awake()
        {
            if (walker == null)
                walker = GetComponent<MockCustomerWalker_Route>();

            if (customerState == null)
                customerState = GetComponent<CustomerState>();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            _waitHash = Animator.StringToHash(waitParameter);
        }

        private void Update()
        {
            if (walker == null || customerState == null || animator == null)
                return;

            bool wait = false;

            // PraySpotで待機中の場合だけWaitをtrueにする
            if (walker.IsWaitingAtPraySpot)
            {
                wait = true;
            }

            // おみくじ売り場へ移動中はWaitをfalseにする
            if (walker.IsMovingToLotteryAfterPray)
            {
                wait = false;
            }

            // Dangerが0になった場合もWaitをfalseにする
            if (customerState.Danger <= 0f)
            {
                wait = false;
            }

            // 救済完了・満足して帰る状態でもWaitをfalseにする
            if (customerState.IsFinished)
            {
                wait = false;
            }

            // 状態が変化したときだけAnimatorを更新
            if (_lastWait != wait)
            {
                animator.SetBool(_waitHash, wait);
                _lastWait = wait;
            }

        }
    }
}
