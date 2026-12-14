
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class BlockageController : MonoBehaviour
{
    public GameObject blockage;
    public TMP_Text buttonText;
    public Image buttonImage;
    public WaterRiseController waterController;

    private bool isBlocked = false;

    void Start()
    {
        isBlocked = false;
        blockage.SetActive(false);

        buttonText.text = "ADD BLOCKAGE";
        buttonImage.color = Color.green;

        waterController.ResetWater();
    }

    public void ToggleBlockage()
    {
        isBlocked = !isBlocked;
        blockage.SetActive(isBlocked);

        if (isBlocked)
        {
            buttonText.text = "REMOVE BLOCKAGE";
            buttonImage.color = Color.red;

            waterController.StartWaterRise();
        }
        else
        {
            buttonText.text = "ADD BLOCKAGE";
            buttonImage.color = Color.green;

            waterController.ResetWater();
        }
    }
}
