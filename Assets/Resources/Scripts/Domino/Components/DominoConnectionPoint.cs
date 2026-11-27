using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class DominoConnectionPoint : MonoBehaviour
{
    [SerializeField] private DominoEnd end;
    [SerializeField, Range(0, 6)] private int value;
    [Tooltip("Solo lectura durante el juego: lo actualiza el sistema según la estructura.")]
    [SerializeField] private bool isAvailable = true;

    public DominoEnd End => end;
    public int Value => value;
    public bool IsAvailable => isAvailable;

    public void Configure(DominoEnd connectionEnd, int connectionValue)
    {
        end = connectionEnd;
        value = connectionValue;
        isAvailable = true;
    }

    internal void SetAvailable(bool available)
    {
        isAvailable = available;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = !Application.isPlaying ? Color.yellow : (isAvailable ? Color.green : Color.red);
        Gizmos.DrawSphere(transform.position, 0.12f);
#if UNITY_EDITOR
        Handles.Label(transform.position + Vector3.up * 0.2f, end + " = " + value);
#endif
    }
}
