using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// The power port on the hull next to the shuttle door. Bring a power cell close to it
// (holding it or throwing it) and it is pulled in. With all three in, the shuttle can
// take off from the cockpit.
public class PowerPort : MonoBehaviour
{
    public GameObject[] slot_cells;           // the cells shown in the port
    public Text label;
    public Light lamp;

    void Start()
    {
        refresh();
    }

    // Each frame: any cell within reach of the port's front is pulled in. (A plain
    // distance check; a trigger can miss a cell that arrives in one big step.)
    void Update()
    {
        Vector3 front = transform.position - transform.right * 0.3f;
        for (int i = PowerCell.all.Count - 1; i >= 0; i--)
        {
            PowerCell cell = PowerCell.all[i];
            Vector3 c = cell.GetComponent<Collider>().bounds.center;
            if ((c - front).magnitude < 0.65f)
            {
                take(cell);
            }
        }
    }

    void take(PowerCell cell)
    {
        if (GameState.cells_delivered.Contains(cell.cell_id))
        {
            return;
        }
        XRGrabInteractable grab = cell.GetComponent<XRGrabInteractable>();
        if (grab != null && grab.isSelected && grab.interactionManager != null)
        {
            grab.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)grab);
        }
        GameState.cells_delivered.Add(cell.cell_id);
        Destroy(cell.gameObject);
        SoundBank.play_at(SoundBank.power_in(), transform.position, 0.9f);
        refresh();
        int n = GameState.cells_delivered.Count;
        string line = n < GameState.CELLS_NEEDED
            ? "Power cell connected. " + n + " of 3. The hull shudders and goes quiet again."
            : "All three cells connected. The engines wake up. Go inside, push the throttle up and press LAUNCH.";
        if (GameFlow.instance != null)
        {
            GameFlow.instance.show_dialogue("Shuttle", line, transform.position + Vector3.up * 0.5f);
        }
    }

    void refresh()
    {
        int n = GameState.cells_delivered.Count;
        for (int i = 0; i < slot_cells.Length; i++)
        {
            slot_cells[i].SetActive(i < n);
        }
        if (label != null)
        {
            label.text = "POWER  " + n + " / 3";
            label.color = n < GameState.CELLS_NEEDED ? new Color(1.0f, 0.3f, 0.2f) : new Color(0.3f, 1.0f, 0.5f);
        }
        if (lamp != null)
        {
            lamp.color = n < GameState.CELLS_NEEDED ? new Color(1.0f, 0.15f, 0.05f) : new Color(0.2f, 1.0f, 0.4f);
        }
    }
}
