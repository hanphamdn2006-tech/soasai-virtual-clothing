using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// 着せ替えの操作（画面のボタン と キーボード）
// ・◀ ▶ ボタン、または ← → キーで服を切り替える
// ・1〜9 キーで、その番号の服に直接切り替える
public class OutfitSwitcher : MonoBehaviour
{
  [Header("参照")]
  [Tooltip("Hierarchy の ClothesFitter")]
  public ClothesFitter fitter;

  [Header("操作")]
  [Tooltip("前の服にするキー")]
  public KeyCode previousKey = KeyCode.LeftArrow;
  [Tooltip("次の服にするキー")]
  public KeyCode nextKey = KeyCode.RightArrow;
  [Tooltip("1〜9 のキーで服を選べるようにする")]
  public bool numberKeys = true;
  [Tooltip("画面に ◀ ▶ ボタンと服の名前を出す")]
  public bool showButtons = true;

  Text _label;
  GameObject _panel;
  Font _font;
  Coroutine _pop;
  int _shown = -2;

  void Start()
  {
    if (fitter == null) fitter = FindFirstObjectByType<ClothesFitter>();
    BuildUI();
    UpdateLabel(false);
  }

  void Update()
  {
    if (fitter == null || fitter.OutfitCount == 0) return;
    if (fitter.CurrentOutfit != _shown) UpdateLabel(false);

    if (Input.GetKeyDown(nextKey)) Next();
    if (Input.GetKeyDown(previousKey)) Previous();
    if (numberKeys)
    {
      for (int i = 0; i < Mathf.Min(9, fitter.OutfitCount); i++)
      {
        if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
        {
          fitter.SetOutfit(i);
          UpdateLabel(true);
        }
      }
    }

    if (_panel != null) _panel.SetActive(showButtons && fitter.OutfitCount > 1);
  }

  public void Next()
  {
    if (fitter == null) return;
    fitter.NextOutfit();
    UpdateLabel(true);
  }

  public void Previous()
  {
    if (fitter == null) return;
    fitter.PreviousOutfit();
    UpdateLabel(true);
  }

  void UpdateLabel(bool animate)
  {
    if (_label == null || fitter == null) return;
    _shown = fitter.CurrentOutfit;
    _label.text = fitter.OutfitCount > 0
      ? fitter.CurrentOutfitName + "  (" + (fitter.CurrentOutfit + 1) + "/" + fitter.OutfitCount + ")"
      : "";
    if (animate)
    {
      if (_pop != null) StopCoroutine(_pop);
      _pop = StartCoroutine(Pop());
    }
  }

  IEnumerator Pop()
  {
    float t = 0f;
    while (t < 0.25f)
    {
      t += Time.deltaTime;
      _label.transform.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, t / 0.25f);
      yield return null;
    }
    _label.transform.localScale = Vector3.one;
  }

  // ---------- 画面の部品を作る ----------

  void BuildUI()
  {
    _font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo", "MS Gothic", "Arial" }, 48);

    var canvasObj = new GameObject("OutfitSwitcherUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
    var canvas = canvasObj.GetComponent<Canvas>();
    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    canvas.sortingOrder = 900; // 撮影の画面（1000）より下
    var scaler = canvasObj.GetComponent<CanvasScaler>();
    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
    scaler.referenceResolution = new Vector2(1920, 1080);
    scaler.matchWidthOrHeight = 0.5f;

    // 画面の左下に [◀] [服の名前] [▶]
    _panel = new GameObject("Panel", typeof(RectTransform));
    _panel.transform.SetParent(canvasObj.transform, false);
    var prt = (RectTransform)_panel.transform;
    prt.anchorMin = prt.anchorMax = new Vector2(0f, 0f);
    prt.pivot = new Vector2(0f, 0f);
    prt.anchoredPosition = new Vector2(40, 40);
    prt.sizeDelta = new Vector2(760, 120);

    MakeButton("Prev", prt, "◀", new Vector2(0, 0), Previous);
    MakeButton("Next", prt, "▶", new Vector2(640, 0), Next);

    var bg = new GameObject("NameBox", typeof(RectTransform), typeof(Image));
    bg.transform.SetParent(prt, false);
    var brt = (RectTransform)bg.transform;
    brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 0f);
    brt.anchoredPosition = new Vector2(130, 0);
    brt.sizeDelta = new Vector2(500, 120);
    var bgImg = bg.GetComponent<Image>();
    bgImg.color = new Color(1f, 1f, 1f, 0.85f);
    bgImg.raycastTarget = false;

    _label = NewText("Name", brt, 44, new Color(0.25f, 0.2f, 0.3f));
  }

  void MakeButton(string name, RectTransform parent, string label, Vector2 pos, UnityEngine.Events.UnityAction onClick)
  {
    var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
    go.transform.SetParent(parent, false);
    var rt = (RectTransform)go.transform;
    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0f);
    rt.anchoredPosition = pos;
    rt.sizeDelta = new Vector2(120, 120);
    go.GetComponent<Image>().color = new Color(1f, 0.45f, 0.65f, 0.95f);
    go.GetComponent<Button>().onClick.AddListener(onClick);
    NewText("Label", rt, 56, Color.white);
    rt.GetComponentInChildren<Text>().text = label;
  }

  Text NewText(string name, RectTransform parent, int size, Color color)
  {
    var go = new GameObject(name, typeof(RectTransform), typeof(Text));
    go.transform.SetParent(parent, false);
    var rt = (RectTransform)go.transform;
    rt.anchorMin = Vector2.zero;
    rt.anchorMax = Vector2.one;
    rt.offsetMin = rt.offsetMax = Vector2.zero;
    var t = go.GetComponent<Text>();
    t.font = _font;
    t.fontSize = size;
    t.color = color;
    t.alignment = TextAnchor.MiddleCenter;
    t.horizontalOverflow = HorizontalWrapMode.Overflow;
    t.verticalOverflow = VerticalWrapMode.Overflow;
    t.raycastTarget = false;
    return t;
  }
}
