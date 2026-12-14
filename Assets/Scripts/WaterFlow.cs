
using UnityEngine;

public class WaterFlow : MonoBehaviour
{
    public float flowSpeed = 0.3f;
    public float waveScale = 8f;

    Renderer waterRenderer;
    Texture2D waterTexture;
    Vector2 textureOffset;

    void Start()
    {
        waterRenderer = GetComponent<Renderer>();

        waterTexture = new Texture2D(128, 128);
        waterTexture.wrapMode = TextureWrapMode.Repeat;

        for (int x = 0; x < 128; x++)
        {
            for (int y = 0; y < 128; y++)
            {
                float wave = Mathf.Sin(x * 0.2f + y * 0.1f) * 0.5f + 0.5f;

                Color waterColor = new Color(
                    0.1f,
                    0.5f + wave * 0.2f,
                    0.9f,
                    1f
                );

                waterTexture.SetPixel(x, y, waterColor);
            }
        }

        waterTexture.Apply();
        waterRenderer.material.mainTexture = waterTexture;
    }

    void Update()
    {
        textureOffset.y += flowSpeed * Time.deltaTime;
        waterRenderer.material.mainTextureOffset = textureOffset;
    }
}
