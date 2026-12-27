using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

// 撮った写真を Google ドライブ（Apps Script）にアップロードして、受け取り用の QR コードを表示する
// ・PurikuraCapture が写真を保存したあと、自動で呼ばれる
// ・QR コードは外部ライブラリなしで作る（QrEncoder）
public class PhotoQRManager : MonoBehaviour
{
  public static PhotoQRManager Instance { get; private set; }

  [Header("アップロード先（Apps Script の Web アプリの URL）")]
  [Tooltip("https://script.google.com/macros/s/.../exec の形の URL")]
  public string uploadUrl = "";
  [Tooltip("Apps Script の API_KEY と同じ合言葉")]
  public string apiKey = "";

  [Header("動き")]
  [Tooltip("撮影したら自動でアップロードして QR コードを出す")]
  public bool autoUpload = true;
  [Tooltip("JPEG にして送る（小さくなって速い）。OFF なら PNG")]
  public bool sendAsJpeg = true;
  [Range(50, 100)] public int jpegQuality = 90;
  [Tooltip("QR コードを表示しておく秒数（0 なら「とじる」を押すまで）")]
  public float popupSeconds = 40f;
  [Tooltip("QR コードの下に出す案内")]
  [TextArea] public string guideText = "スマホのカメラで読み取って、写真を保存してね！\n写真は1時間後に自動で消えます";

  [Header("画面（空なら自動で作る）")]
  public GameObject qrPopupPanel;
  public RawImage qrCodeImage;
  public RawImage photoPreview;
  public Button closeButton;

  [Tooltip("このキーで QR コードの画面を閉じる")]
  public KeyCode closeKey = KeyCode.Escape;

  /// <summary>QR コードの画面（お客さん用の画面に移せる）</summary>
  public Canvas PopupCanvas { get; private set; }

  Text _status, _guide;
  Font _font;
  bool _isUploading;
  Coroutine _autoClose;
  Texture2D _qrTex, _previewTex;

  [Serializable]
  class UploadRequest { public string key; public string filename; public string mimeType; public string data; }
  [Serializable]
  class UploadResponse { public bool ok; public string url; public string error; }

  void Awake()
  {
    Instance = this;
  }

  void Start()
  {
    if (qrPopupPanel == null) BuildUI();
    if (qrPopupPanel != null) qrPopupPanel.SetActive(false);
    if (closeButton != null) closeButton.onClick.AddListener(ClosePopup);
  }

  void Update()
  {
    if (qrPopupPanel != null && qrPopupPanel.activeSelf && Input.GetKeyDown(closeKey)) ClosePopup();
  }

  void OnDestroy()
  {
    if (Instance == this) Instance = null;
    if (_qrTex != null) Destroy(_qrTex);
    if (_previewTex != null) Destroy(_previewTex);
  }

  /// <summary>撮影が終わったときに呼ぶ（PurikuraCapture から自動で呼ばれる）</summary>
  public void OnPhotoCaptured(Texture2D photo, string savedPath)
  {
    if (!autoUpload || photo == null) return;
    if (_isUploading)
    {
      Debug.LogWarning("PhotoQRManager: アップロード中なので、この写真は送りませんでした");
      return;
    }
    StartCoroutine(UploadPhoto(photo, savedPath));
  }

  /// <summary>保存してある写真のファイルを送る</summary>
  public void OnPhotoCaptured(string photoPath)
  {
    if (!File.Exists(photoPath))
    {
      Debug.LogError("PhotoQRManager: 写真が見つかりません: " + photoPath);
      return;
    }
    var tex = new Texture2D(2, 2);
    if (!tex.LoadImage(File.ReadAllBytes(photoPath)))
    {
      Debug.LogError("PhotoQRManager: 写真を読み込めませんでした: " + photoPath);
      Destroy(tex);
      return;
    }
    if (!_isUploading) StartCoroutine(UploadPhoto(tex, photoPath));
  }

  IEnumerator UploadPhoto(Texture2D photo, string savedPath)
  {
    _isUploading = true;

    // 写真の表示（コピーを作って持っておく）
    if (_previewTex != null) Destroy(_previewTex);
    _previewTex = new Texture2D(photo.width, photo.height, TextureFormat.RGB24, false);
    _previewTex.SetPixels32(photo.GetPixels32());
    _previewTex.Apply(false);
    if (photoPreview != null)
    {
      photoPreview.texture = _previewTex;
      var fit = photoPreview.GetComponent<AspectRatioFitter>();
      if (fit != null) fit.aspectRatio = (float)photo.width / photo.height;
    }
    if (qrCodeImage != null) qrCodeImage.enabled = false;
    SetStatus("写真を送っています…");
    ShowPopup();

    if (string.IsNullOrEmpty(uploadUrl) || !uploadUrl.StartsWith("https://"))
    {
      SetStatus("アップロード先が設定されていません\n（PhotoQRManager の Upload Url）");
      Debug.LogError("PhotoQRManager: Upload Url に Apps Script の URL を入れてください");
      _isUploading = false;
      StartAutoClose();
      yield break;
    }

    byte[] bytes = sendAsJpeg ? _previewTex.EncodeToJPG(jpegQuality) : _previewTex.EncodeToPNG();
    string baseName = string.IsNullOrEmpty(savedPath) ? "purikura_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") : Path.GetFileNameWithoutExtension(savedPath);
    var req = new UploadRequest
    {
      key = apiKey,
      filename = baseName + (sendAsJpeg ? ".jpg" : ".png"),
      mimeType = sendAsJpeg ? "image/jpeg" : "image/png",
      data = Convert.ToBase64String(bytes),
    };
    byte[] body = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(req));

    using (var request = new UnityWebRequest(uploadUrl, UnityWebRequest.kHttpVerbPOST))
    {
      request.uploadHandler = new UploadHandlerRaw(body);
      request.downloadHandler = new DownloadHandlerBuffer();
      request.SetRequestHeader("Content-Type", "text/plain;charset=utf-8");
      request.timeout = 60;
      yield return request.SendWebRequest();

      if (request.result != UnityWebRequest.Result.Success)
      {
        SetStatus("送れませんでした（インターネットを確認してね）");
        Debug.LogError("PhotoQRManager: アップロード失敗: " + request.error + "\n" + request.downloadHandler.text);
      }
      else
      {
        string text = request.downloadHandler.text;
        UploadResponse res = null;
        try { res = JsonUtility.FromJson<UploadResponse>(text); } catch { }

        if (res != null && res.ok && Uri.TryCreate(res.url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
          ShowQR(res.url);
          SetStatus("");
        }
        else
        {
          SetStatus("送れませんでした（サーバーの設定を確認してね）");
          Debug.LogError("PhotoQRManager: サーバーからの返事が正しくありません: " + (res != null ? res.error : text));
        }
      }
    }

    _isUploading = false;
    StartAutoClose();
  }

  void ShowQR(string url)
  {
    if (_qrTex != null) Destroy(_qrTex);
    try
    {
      _qrTex = QrEncoder.EncodeToTexture(url, 10, 4);
    }
    catch (Exception e)
    {
      Debug.LogError("PhotoQRManager: QR コードを作れませんでした: " + e.Message);
      return;
    }
    if (qrCodeImage != null)
    {
      qrCodeImage.texture = _qrTex;
      qrCodeImage.enabled = true;
    }
    Debug.Log("PhotoQRManager: QR コードを表示しました → " + url);
  }

  void ShowPopup()
  {
    if (qrPopupPanel != null) qrPopupPanel.SetActive(true);
    if (_guide != null) _guide.text = guideText;
  }

  void StartAutoClose()
  {
    if (_autoClose != null) StopCoroutine(_autoClose);
    if (popupSeconds > 0f) _autoClose = StartCoroutine(AutoClose());
  }

  IEnumerator AutoClose()
  {
    yield return new WaitForSeconds(popupSeconds);
    ClosePopup();
  }

  /// <summary>QR コードの画面を閉じる</summary>
  public void ClosePopup()
  {
    if (qrPopupPanel != null) qrPopupPanel.SetActive(false);
    if (qrCodeImage != null) qrCodeImage.texture = null;
  }

  /// <summary>ピクチャフォルダ（KisekaePurikura）の最新の写真を送る</summary>
  public void UploadLatestPhoto()
  {
    var cap = FindFirstObjectByType<PurikuraCapture>();
    string folder = cap != null ? cap.SaveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    if (!Directory.Exists(folder)) { Debug.LogWarning("PhotoQRManager: フォルダがありません: " + folder); return; }
    var files = Directory.GetFiles(folder, "*.png");
    if (files.Length == 0) { Debug.LogWarning("PhotoQRManager: PNG 画像がありません"); return; }
    Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
    OnPhotoCaptured(files[0]);
  }

  void SetStatus(string s)
  {
    if (_status != null)
    {
      _status.text = s;
      _status.gameObject.SetActive(!string.IsNullOrEmpty(s));
    }
  }

  // ---------- 画面の部品を作る ----------

  void BuildUI()
  {
    _font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo", "MS Gothic", "Arial" }, 48);

    var canvasObj = new GameObject("PhotoQRUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
    var canvas = canvasObj.GetComponent<Canvas>();
    PopupCanvas = canvas;
    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    canvas.sortingOrder = 1100; // 撮影の画面（1000）より上
    var scaler = canvasObj.GetComponent<CanvasScaler>();
    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
    scaler.referenceResolution = new Vector2(1920, 1080);
    scaler.matchWidthOrHeight = 0.5f;

    // うしろを暗くする
    var dim = NewImage("Popup", canvasObj.transform, new Color(0f, 0f, 0f, 0.65f));
    Stretch(dim.rectTransform);
    qrPopupPanel = dim.gameObject;

    // 白いカード
    var card = NewImage("Card", dim.transform, new Color(1f, 0.97f, 0.98f, 1f));
    var crt = card.rectTransform;
    crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
    crt.sizeDelta = new Vector2(1500, 820);

    // 左：撮った写真
    var pre = new GameObject("Photo", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
    pre.transform.SetParent(crt, false);
    var prt = (RectTransform)pre.transform;
    prt.anchorMin = new Vector2(0.03f, 0.18f); prt.anchorMax = new Vector2(0.58f, 0.95f);
    prt.offsetMin = prt.offsetMax = Vector2.zero;
    photoPreview = pre.GetComponent<RawImage>();
    photoPreview.raycastTarget = false;
    var fit = pre.GetComponent<AspectRatioFitter>();
    fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
    fit.aspectRatio = 16f / 9f;

    // 右：QR コード
    var qr = new GameObject("QR", typeof(RectTransform), typeof(RawImage));
    qr.transform.SetParent(crt, false);
    var qrt = (RectTransform)qr.transform;
    qrt.anchorMin = qrt.anchorMax = new Vector2(0.79f, 0.6f);
    qrt.sizeDelta = new Vector2(480, 480);
    qrCodeImage = qr.GetComponent<RawImage>();
    qrCodeImage.raycastTarget = false;
    qrCodeImage.enabled = false;

    // 送信中などの表示（QR コードの場所）
    _status = NewText("Status", qrt, 40, new Color(0.35f, 0.3f, 0.4f));
    Stretch(_status.rectTransform);

    // 案内
    _guide = NewText("Guide", crt, 40, new Color(0.3f, 0.25f, 0.35f));
    var grt = _guide.rectTransform;
    grt.anchorMin = new Vector2(0.03f, 0.02f); grt.anchorMax = new Vector2(0.78f, 0.17f);
    grt.offsetMin = grt.offsetMax = Vector2.zero;
    _guide.text = guideText;

    // とじるボタン
    var btnImg = NewImage("CloseButton", crt, new Color(1f, 0.45f, 0.65f, 1f));
    var brt = btnImg.rectTransform;
    brt.anchorMin = brt.anchorMax = new Vector2(0.79f, 0.1f);
    brt.sizeDelta = new Vector2(300, 100);
    closeButton = btnImg.gameObject.AddComponent<Button>();
    var bt = NewText("Label", brt, 48, Color.white);
    Stretch(bt.rectTransform);
    bt.text = "とじる";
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
    var go = new GameObject(name, typeof(RectTransform), typeof(Text));
    go.transform.SetParent(parent, false);
    var t = go.GetComponent<Text>();
    t.font = _font;
    t.fontSize = size;
    t.color = color;
    t.alignment = TextAnchor.MiddleCenter;
    t.horizontalOverflow = HorizontalWrapMode.Wrap;
    t.verticalOverflow = VerticalWrapMode.Overflow;
    t.raycastTarget = false;
    return t;
  }

  static void Stretch(RectTransform rt)
  {
    rt.anchorMin = Vector2.zero;
    rt.anchorMax = Vector2.one;
    rt.offsetMin = rt.offsetMax = Vector2.zero;
  }
}
