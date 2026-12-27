using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

// 着せ替えプリクラの「撮影」機能
// ・スペースキー または 画面の「撮影」ボタンで撮影スタート
// ・カウントダウン → フラッシュ → 写真を保存 → 撮った写真をしばらく表示
// 写真には、カメラ映像と服だけが写る（骨格の線やボタンは写らない）
public class PurikuraCapture : MonoBehaviour
{
  [Header("参照")]
  [Tooltip("Hierarchy の ClothesFitter")]
  public ClothesFitter fitter;

  [Header("撮影")]
  [Tooltip("このキーで撮影する")]
  public KeyCode shutterKey = KeyCode.Space;
  [Tooltip("画面に「撮影」ボタンを出す")]
  public bool showButton = true;
  [Tooltip("カウントダウンの秒数")]
  [Range(1, 10)] public int countdownSeconds = 3;
  [Tooltip("撮った写真を表示しておく秒数")]
  [Range(0f, 10f)] public float previewSeconds = 3f;
  [Tooltip("左右反転して保存する（画面が鏡のように見えているときにON）")]
  public bool flipHorizontally = false;

  [Header("保存先")]
  [Tooltip("保存するフォルダ名（「ピクチャ」フォルダの中に作られる）")]
  public string folderName = "KisekaePurikura";

  bool _busy;
  Canvas _canvas, _buttonCanvas;

  /// <summary>カウントダウン・フラッシュ・撮った写真を出す画面（お客さん用の画面に移せる）</summary>
  public Canvas EffectsCanvas => _canvas;
  Text _countText, _messageText;
  Image _flash;
  RawImage _preview;
  GameObject _previewFrame, _button;
  Texture2D _lastPhoto;
  Font _font;

  public string SaveFolder =>
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), folderName);

  void Start()
  {
    if (fitter == null) fitter = FindFirstObjectByType<ClothesFitter>();
    BuildUI();
  }

  void Update()
  {
    if (Input.GetKeyDown(shutterKey)) StartCapture();
  }

  public void StartCapture()
  {
    if (_busy) return;
    if (fitter == null)
    {
      Debug.LogError("PurikuraCapture: Fitter に ClothesFitter を設定してください");
      return;
    }
    StartCoroutine(CaptureRoutine());
  }

  IEnumerator CaptureRoutine()
  {
    _busy = true;
    if (_button != null) _button.SetActive(false);
    _previewFrame.SetActive(false);

    // カウントダウン
    _countText.gameObject.SetActive(true);
    for (int i = countdownSeconds; i >= 1; i--)
    {
      _countText.text = i.ToString();
      float t = 0f;
      while (t < 1f)
      {
        t += Time.deltaTime;
        // 数字が少しずつ小さくなる演出
        float s = Mathf.Lerp(1.4f, 1f, Mathf.Clamp01(t * 3f));
        _countText.transform.localScale = Vector3.one * s;
        yield return null;
      }
    }
    _countText.gameObject.SetActive(false);

    // 撮影（画面の描画が終わってから）
    yield return new WaitForEndOfFrame();
    var photo = fitter.ComposePhoto(flipHorizontally);

    // フラッシュ
    StartCoroutine(Flash());

    if (photo == null)
    {
      ShowMessage("撮影できませんでした");
      Debug.LogError("PurikuraCapture: カメラ映像が取得できませんでした");
    }
    else
    {
      string path = Save(photo);
      // QR コードで受け取れるようにアップロード（PhotoQRManager があるときだけ）
      if (PhotoQRManager.Instance != null) PhotoQRManager.Instance.OnPhotoCaptured(photo, path);
      if (_lastPhoto != null) Destroy(_lastPhoto);
      _lastPhoto = photo;
      ShowPreview(photo);
      ShowMessage(path != null ? "保存しました！" : "保存に失敗しました");
      if (previewSeconds > 0f) yield return new WaitForSeconds(previewSeconds);
      _previewFrame.SetActive(false);
    }

    yield return new WaitForSeconds(0.3f);
    _messageText.gameObject.SetActive(false);
    if (_button != null) _button.SetActive(showButton);
    _busy = false;
  }

  string Save(Texture2D photo)
  {
    try
    {
      Directory.CreateDirectory(SaveFolder);
      string path = Path.Combine(SaveFolder, "purikura_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
      File.WriteAllBytes(path, photo.EncodeToPNG());
      Debug.Log("PurikuraCapture: 保存しました → " + path);
      return path;
    }
    catch (Exception e)
    {
      Debug.LogError("PurikuraCapture: 保存に失敗しました: " + e.Message);
      return null;
    }
  }

  IEnumerator Flash()
  {
    _flash.gameObject.SetActive(true);
    float t = 0f;
    while (t < 0.5f)
    {
      t += Time.deltaTime;
      _flash.color = new Color(1f, 1f, 1f, 1f - t / 0.5f);
      yield return null;
    }
    _flash.gameObject.SetActive(false);
  }

  void ShowPreview(Texture2D photo)
  {
    _preview.texture = photo;
    var fitterAspect = _preview.GetComponent<AspectRatioFitter>();
    fitterAspect.aspectRatio = (float)photo.width / photo.height;
    _previewFrame.SetActive(true);
  }

  void ShowMessage(string msg)
  {
    _messageText.text = msg;
    _messageText.gameObject.SetActive(true);
  }

  // ---------- 画面の部品を作る ----------

  void BuildUI()
  {
    _font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo", "MS Gothic", "Arial" }, 64);

    var canvasObj = new GameObject("PurikuraCaptureUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
    _canvas = canvasObj.GetComponent<Canvas>();
    _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    _canvas.sortingOrder = 1000;
    var scaler = canvasObj.GetComponent<CanvasScaler>();
    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
    scaler.referenceResolution = new Vector2(1920, 1080);
    scaler.matchWidthOrHeight = 0.5f;

    // フラッシュ（画面全体の白）
    _flash = NewImage("Flash", canvasObj.transform, Color.white);
    Stretch(_flash.rectTransform, 0f);
    _flash.raycastTarget = false;
    _flash.gameObject.SetActive(false);

    // 撮った写真（白いふち付き）
    var frame = NewImage("PreviewFrame", canvasObj.transform, Color.white);
    var frt = frame.rectTransform;
    frt.anchorMin = new Vector2(0.15f, 0.12f);
    frt.anchorMax = new Vector2(0.85f, 0.92f);
    frt.offsetMin = frt.offsetMax = Vector2.zero;
    frame.color = new Color(0f, 0f, 0f, 0.6f);
    _previewFrame = frame.gameObject;

    var border = NewImage("Border", frt, Color.white);
    border.raycastTarget = false;
    var brt = border.rectTransform;
    brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
    var borderFit = border.gameObject.AddComponent<AspectRatioFitter>();
    borderFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

    var pre = new GameObject("Photo", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
    pre.transform.SetParent(frt, false);
    _preview = pre.GetComponent<RawImage>();
    _preview.raycastTarget = false;
    var preFit = pre.GetComponent<AspectRatioFitter>();
    preFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
    var prt = (RectTransform)pre.transform;
    prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
    // ふちは写真より少し大きく
    StartCoroutine(SyncBorder(prt, brt));
    _previewFrame.SetActive(false);

    // カウントダウンの数字
    _countText = NewText("Count", canvasObj.transform, 300, Color.white);
    Stretch(_countText.rectTransform, 0f);
    _countText.gameObject.SetActive(false);

    // メッセージ
    _messageText = NewText("Message", canvasObj.transform, 64, Color.white);
    var mrt = _messageText.rectTransform;
    mrt.anchorMin = new Vector2(0f, 0f);
    mrt.anchorMax = new Vector2(1f, 0.12f);
    mrt.offsetMin = mrt.offsetMax = Vector2.zero;
    _messageText.gameObject.SetActive(false);

    // 撮影ボタン（操作用の画面に置く）
    var btnCanvasObj = new GameObject("PurikuraShutterUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
    _buttonCanvas = btnCanvasObj.GetComponent<Canvas>();
    _buttonCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
    _buttonCanvas.sortingOrder = 1000;
    var bscaler = btnCanvasObj.GetComponent<CanvasScaler>();
    bscaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
    bscaler.referenceResolution = new Vector2(1920, 1080);
    bscaler.matchWidthOrHeight = 0.5f;
    var btnImg = NewImage("ShutterButton", btnCanvasObj.transform, new Color(1f, 0.45f, 0.65f, 0.95f));
    var bt = btnImg.rectTransform;
    bt.anchorMin = bt.anchorMax = new Vector2(1f, 0f);
    bt.pivot = new Vector2(1f, 0f);
    bt.sizeDelta = new Vector2(260, 120);
    bt.anchoredPosition = new Vector2(-40, 40);
    var btn = btnImg.gameObject.AddComponent<Button>();
    btn.onClick.AddListener(StartCapture);
    var btnText = NewText("Label", bt, 56, Color.white);
    Stretch(btnText.rectTransform, 0f);
    btnText.text = "撮影";
    btnText.raycastTarget = false;
    _button = btnImg.gameObject;
    _button.SetActive(showButton);
  }

  IEnumerator SyncBorder(RectTransform photo, RectTransform border)
  {
    var borderFit = border.GetComponent<AspectRatioFitter>();
    var photoFit = photo.GetComponent<AspectRatioFitter>();
    while (true)
    {
      if (border.gameObject.activeInHierarchy)
      {
        borderFit.aspectRatio = photoFit.aspectRatio;
        // 写真は白いふちの内側に少し小さく表示
        photo.localScale = Vector3.one * 0.94f;
      }
      yield return null;
    }
  }

  Image NewImage(string name, Transform parent, Color color)
  {
    var go = new GameObject(name, typeof(RectTransform), typeof(Image));
    go.transform.SetParent(parent, false);
    var img = go.GetComponent<Image>();
    img.color = color;
    return img;
  }

  Text NewText(string name, Transform parent, int size, Color color)
  {
    var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
    go.transform.SetParent(parent, false);
    var t = go.GetComponent<Text>();
    t.font = _font;
    t.fontSize = size;
    t.color = color;
    t.alignment = TextAnchor.MiddleCenter;
    t.horizontalOverflow = HorizontalWrapMode.Overflow;
    t.verticalOverflow = VerticalWrapMode.Overflow;
    t.raycastTarget = false;
    var o = go.GetComponent<Outline>();
    o.effectColor = new Color(1f, 0.4f, 0.6f, 1f);
    o.effectDistance = new Vector2(4, -4);
    return t;
  }

  static void Stretch(RectTransform rt, float margin)
  {
    rt.anchorMin = Vector2.zero;
    rt.anchorMax = Vector2.one;
    rt.offsetMin = new Vector2(margin, margin);
    rt.offsetMax = new Vector2(-margin, -margin);
  }

  void OnDestroy()
  {
    if (_lastPhoto != null) Destroy(_lastPhoto);
    if (_canvas != null) Destroy(_canvas.gameObject);
    if (_buttonCanvas != null) Destroy(_buttonCanvas.gameObject);
  }
}
