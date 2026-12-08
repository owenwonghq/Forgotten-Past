using System.Collections.Generic;
using UnityEngine;

public class UIPageManager : MonoBehaviour
{
    [Tooltip("Drag Page 1 through Page 7 panels here in order")]
    public List<GameObject> pages = new List<GameObject>();

    void Start()
    {
        ShowPage(0); // Start on Page 1 (Forgotten Past title)
    }

    public void ShowPage(int pageIndex)
    {
        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i] != null)
                pages[i].SetActive(i == pageIndex);
        }
    }

    // Convenient helper to wire up any "Next" or "Continue" button
    public void NextPage()
    {
        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i] != null && pages[i].activeSelf && i + 1 < pages.Count)
            {
                ShowPage(i + 1);
                return;
            }
        }
    }
}