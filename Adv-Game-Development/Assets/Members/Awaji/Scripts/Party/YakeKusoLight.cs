using UnityEngine;

public class YakeKusoLight : MonoBehaviour
{
    [SerializeField] private Light tourou;

    private float timer = 0f;
    private float hue = 0f;

    void Update()
    {
        timer += Time.deltaTime;

        if (timer >= 0.1f)
        {
            timer = 0f;

            hue += 0.1667f;

            if (hue >= 1f)
            {
                hue = 0f;
            }

            tourou.color = Color.HSVToRGB(hue, 1f, 1f);
        }
    }
}