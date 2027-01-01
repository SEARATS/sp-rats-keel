using AnchorChain;
using UnityEngine;

namespace MissileBell;

[ACPlugin("com.you.missilebell", "Missile Bell", "1.0.0")]
public class Plugin : MonoBehaviour, IAnchorChainMod
{
    public void TriggerEntryPoint() => Bell.Start();
}
