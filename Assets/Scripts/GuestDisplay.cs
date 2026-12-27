using UnityEngine;
using UnityEngine.UI;

// お客さん用のモニター（2画面目）に、カメラ映像＋服、カウントダウン、撮った写真、QRコードだけを出す
// ・PC の画面（1画面目）はこれまでどおり操作用
// ・アプリとして書き出したときは、つないだモニターに自動で全画面表示される
// ・Unity エディターで試すときは、Game ウィンドウをもう1つ開いて「Display 2」にする
[DefaultExecutionOrder(10001)]
public class GuestDisplay : MonoBehaviour
{
  [Tooltip("Hierarchy の ClothesFitter")]
  public ClothesFitter fitter;
  [Tooltip("お客さん用の画面の番号（1 = 2画面目）")]
  public int guestDisplay = 1;
  [Tooltip("お客さん用の画面で、左右を反転する（鏡のように見せる）")]
  public bool mirror = false;
  [Tooltip("お客さん用の画面で、映像を画面いっぱいに広げる（はみ出した部分は切れる）。OFF なら全体が入るように表示")]
  public bool fillScreen = true;

  Canvas _canvas;
  RawImage _cam, _clothes;
  RectTransform _frame;
  AspectRatioFitter _fit;
  bool _active;

  void Start()
  {
    if (fitter == null) fitter = FindFirstObjectByType<ClothesFitter>();

#if UNITY_EDITOR
    // エディターでは Game ウィンドウの「Display 2」で見られる
    _active = guestDisplay > 0;
#else
    // アプリでは、モニターがつながっているときだけ使う
    if (guestDisplay > 0 && guestDisplay < Display.displays.Length)
    {
      Display.displays[guestDisplay].Activate();
      _active = true;
    }
#endif
    if (!_active)
    {
      Debug.Log("GuestDisplay: 2画面目が見つからないので、1画面で動きます");
      return;
    }

    // 2画面目用のカメラ（背景を黒にするだけ）
    var camObj = new GameObject("GuestDisplayCamera");
    var cam = camObj.AddComponent<Camera>();
    cam.targetDisplay = guestDisplay;
    cam.clearFlags = CameraClearFlags.SolidColor;
    cam.backgroundColor = Color.black;
    cam.cullingMask = 0;
    cam.depth = -100;

    // カメラ映像と服を表示する画面
    var canvasObj = new GameObject("GuestDisplayUI", typeof(Canvas), typeof(CanvasScaler));
    _canvas = canvasObj.GetComponent<Canvas>();
    _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    _canvas.targetDisplay = guestDisplay;
    _canvas.sortingOrder = 0;
    var scaler = canvasObj.GetComponent<CanvasScaler>();
    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
    scaler.referenceResolution = new Vector2(1920, 1080);
    scaler.matchWidthOrHeight = 0.5f;

    var frameObj = new GameObject("Frame", typeof(RectTransform), typeof(AspectRatioFitter));
    frameObj.transform.SetParent(canvasObj.transform, false);
    _frame = (RectTransform)frameObj.transform;
    _frame.anchorMin = _frame.anchorMax = new Vector2(0.5f, 0.5f);
    _fit = frameObj.GetComponent<AspectRatioFitter>();
    _fit.aspectMode = fillScreen ? AspectRatioFitter.AspectMode.EnvelopeParent : AspectRatioFitter.AspectMode.FitInParent;
    _fit.aspectRatio = 16f / 9f;

    _cam = NewLayer("Camera");
    _clothes = NewLayer("Clothes");

    // カウントダウン・撮った写真・QR コードを、お客さん用の画面に移す
    var cap = FindFirstObjectByType<PurikuraCapture>();
    if (cap != null && cap.EffectsCanvas != null) cap.EffectsCanvas.targetDisplay = guestDisplay;
    var qr = FindFirstObjectByType<PhotoQRManager>();
    if (qr != null && qr.PopupCanvas != null) qr.PopupCanvas.targetDisplay = guestDisplay;
  }

  RawImage NewLayer(string name)
  {
    var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
    go.transform.SetParent(_frame, false);
    var rt = (RectTransform)go.transform;
    rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
    rt.offsetMin = rt.offsetMax = Vector2.zero;
    var img = go.GetComponent<RawImage>();
    img.raycastTarget = false;
    return img;
  }

  void LateUpdate()
  {
    if (!_active || fitter == null) return;

    // 操作用の画面と同じものを、お客さん用の画面にも出す
    var src = fitter.CameraImage;
    if (src != null && src.texture != null)
    {
      _cam.texture = src.texture;
      _cam.uvRect = src.uvRect;
      _cam.enabled = true;
      var size = src.rectTransform.rect.size;
      if (size.y > 1f) _fit.aspectRatio = Mathf.Abs(size.x / size.y);
    }
    else
    {
      _cam.enabled = false;
    }

    var cl = fitter.ClothesImage;
    if (cl != null)
    {
      _clothes.texture = cl.texture;
      _clothes.material = cl.material;
      _clothes.uvRect = cl.uvRect;
      _clothes.enabled = cl.enabled && cl.texture != null;
    }

    _frame.localScale = new Vector3(mirror ? -1f : 1f, 1f, 1f);
    _fit.aspectMode = fillScreen ? AspectRatioFitter.AspectMode.EnvelopeParent : AspectRatioFitter.AspectMode.FitInParent;
  }
}
