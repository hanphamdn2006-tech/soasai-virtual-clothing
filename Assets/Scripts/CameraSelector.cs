using System.Collections;
using Mediapipe.Unity;
using Mediapipe.Unity.Sample;
using UnityEngine;
using UnityEngine.UI;

// 使うカメラを選ぶ
// ・F2 キーで、つながっているカメラを順番に切り替える
// ・選んだカメラは覚えておいて、次に起動したときも自動でそのカメラを使う
public class CameraSelector : MonoBehaviour
{
  [Tooltip("使いたいカメラの名前（一部だけでもよい）。空なら、前回選んだカメラを使う")]
  public string preferredCameraName = "";
  [Tooltip("このキーでカメラを切り替える")]
  public KeyCode switchKey = KeyCode.F2;
  [Tooltip("切り替えたときに、カメラの名前を画面に出す秒数")]
  public float labelSeconds = 3f;

  const string PrefKey = "KisekaePurikura.Camera";
  Text _label;
  Coroutine _hide;

  IEnumerator Start()
  {
    BuildUI();

    // カメラが動き出すまで待つ
    yield return new WaitUntil(() => ImageSourceProvider.ImageSource is WebCamSource src && src.isPrepared);

    string want = !string.IsNullOrEmpty(preferredCameraName) ? preferredCameraName : PlayerPrefs.GetString(PrefKey, "");
    if (string.IsNullOrEmpty(want)) yield break;

    var names = ImageSourceProvider.ImageSource.sourceCandidateNames;
    if (names == null) yield break;
    int idx = System.Array.FindIndex(names, n => n == want);
    if (idx < 0) idx = System.Array.FindIndex(names, n => n.ToLower().Contains(want.ToLower()));
    if (idx < 0)
    {
      Debug.LogWarning("CameraSelector: 「" + want + "」というカメラが見つかりません。つながっているカメラ: " + string.Join(" / ", names));
      yield break;
    }
    if (names[idx] != ImageSourceProvider.ImageSource.sourceName) Use(idx);
  }

  void Update()
  {
    if (Input.GetKeyDown(switchKey)) Next();
  }

  /// <summary>次のカメラに切り替える</summary>
  public void Next()
  {
    var src = ImageSourceProvider.ImageSource;
    if (!(src is WebCamSource)) return;
    var names = src.sourceCandidateNames;
    if (names == null || names.Length == 0)
    {
      ShowLabel("カメラが見つかりません");
      return;
    }
    int cur = System.Array.IndexOf(names, src.sourceName);
    Use((cur + 1) % names.Length);
  }

  void Use(int index)
  {
    var src = ImageSourceProvider.ImageSource;
    var names = src.sourceCandidateNames;
    src.SelectSource(index);
    PlayerPrefs.SetString(PrefKey, names[index]);
    PlayerPrefs.Save();

    // 新しいカメラで、検出をはじめからやり直す
    var runner = FindFirstObjectByType<Mediapipe.Unity.Sample.PoseLandmarkDetection.PoseLandmarkerRunner>();
    if (runner != null) runner.Play();

    ShowLabel("カメラ：" + names[index] + "  (" + (index + 1) + "/" + names.Length + ")");
    Debug.Log("CameraSelector: カメラを切り替えました → " + names[index]);
  }

  void ShowLabel(string text)
  {
    if (_label == null) return;
    _label.text = text;
    _label.gameObject.SetActive(true);
    if (_hide != null) StopCoroutine(_hide);
    _hide = StartCoroutine(HideLater());
  }

  IEnumerator HideLater()
  {
    yield return new WaitForSeconds(labelSeconds);
    _label.gameObject.SetActive(false);
  }

  void BuildUI()
  {
    var canvasObj = new GameObject("CameraSelectorUI", typeof(Canvas), typeof(CanvasScaler));
    var canvas = canvasObj.GetComponent<Canvas>();
    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
    canvas.sortingOrder = 1200;
    var scaler = canvasObj.GetComponent<CanvasScaler>();
    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
    scaler.referenceResolution = new Vector2(1920, 1080);
    scaler.matchWidthOrHeight = 0.5f;

    var go = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(Outline));
    go.transform.SetParent(canvasObj.transform, false);
    var rt = (RectTransform)go.transform;
    rt.anchorMin = new Vector2(0f, 0.88f); rt.anchorMax = new Vector2(1f, 1f);
    rt.offsetMin = rt.offsetMax = Vector2.zero;
    _label = go.GetComponent<Text>();
    _label.font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo", "MS Gothic", "Arial" }, 40);
    _label.fontSize = 44;
    _label.color = Color.white;
    _label.alignment = TextAnchor.MiddleCenter;
    _label.raycastTarget = false;
    go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
    go.SetActive(false);
  }
}
