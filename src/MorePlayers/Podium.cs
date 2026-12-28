using System;
using System.Globalization;
using UnityEngine;

namespace MorePlayers
{
    // RunEndPoses.Initialise (818B90) has one statue set per player count 1-4 and shows none above four.
    internal static class Podium
    {
        const int Stock = 4;
        static int _for;
        static GameObject _extra;
        static Transform _first, _follow, _look;
        static Vector3 _firstAt, _cameraBy, _lookBy;

        internal struct Layout
        {
            internal int First, Second;
            internal Vector3 FirstBy, SecondBy, Camera, Look;
            internal float Raise;
        }

        // Two of the game's own sets side by side, three statues on the first; the camera backs off to hold both.
        static Layout For(int players) => new Layout
        {
            First = 3, Second = players - 3,
            FirstBy = new Vector3(-2.1f, 0f, 0f), SecondBy = new Vector3(players == 5 ? 1.8f : 2.1f, 0f, 0f),
            Camera = new Vector3(1.6f, -0.3f, -2.7f),
        };

        internal static void Arrange(RunEndPoses poses)
        {
            var players = PlayerManager.Instance.players;
            if (players.Count <= Stock) return;
            // The game's loop stops at the first player once no set matches the count.
            for (int i = 1; i < players.Count; i++) players[i].PushInputBlock();
            Arrange(poses, For(players.Count));
        }

        static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<EndRunPlayerModel> Set(RunEndPoses poses, int count) => count switch
        {
            1 => poses.modelsPlayerCount1,
            2 => poses.modelsPlayerCount2,
            3 => poses.modelsPlayerCount3,
            _ => poses.modelsPlayerCount4,
        };

        internal static void Arrange(RunEndPoses poses, Layout layout)
        {
            var players = PlayerManager.Instance.players;
            var firstSet = Set(poses, layout.First);
            var secondSet = Set(poses, layout.Second);
            var firstRoot = firstSet[0].transform.parent;
            var secondRoot = secondSet[0].transform.parent;

            if (_extra != null) UnityEngine.Object.Destroy(_extra);
            if (_for == poses.GetInstanceID() && _first != null)
            {
                _first.position = _firstAt;
                Shift(_follow, -_cameraBy);
                Shift(_look, -_lookBy);
            }
            _for = poses.GetInstanceID();
            _first = firstRoot; _firstAt = firstRoot.position;
            _follow = poses.virtualCamera != null ? poses.virtualCamera.Follow : null;
            _look = poses.virtualCamera != null ? poses.virtualCamera.LookAt : null;
            _cameraBy = layout.Camera; _lookBy = layout.Look;

            for (int k = 1; k <= Stock; k++) Set(poses, k)[0].transform.parent.gameObject.SetActive(false);
            _extra = UnityEngine.Object.Instantiate(secondRoot.gameObject, secondRoot.parent);
            _extra.name = "PlayersExtra";
            firstRoot.position = _firstAt + layout.FirstBy;
            _extra.transform.position = _extra.transform.position + layout.SecondBy + Vector3.up * layout.Raise;
            if (layout.Raise != 0f) Lift(_extra.transform, layout.Raise);

            var extras = new EndRunPlayerModel[layout.Second];
            for (int i = 0; i < extras.Length && i < secondSet.Length; i++)
            {
                int at = secondSet[i].transform.GetSiblingIndex();
                if (secondSet[i].transform.parent == secondRoot && at < _extra.transform.childCount)
                    extras[i] = _extra.transform.GetChild(at).GetComponent<EndRunPlayerModel>();
            }
            Shift(_follow, layout.Camera);
            Shift(_look, layout.Look);

            firstRoot.gameObject.SetActive(true);
            _extra.SetActive(true);
            for (int i = 0; i < firstSet.Length; i++) firstSet[i].gameObject.SetActive(false);
            for (int i = 0; i < extras.Length; i++) if (extras[i] != null) extras[i].gameObject.SetActive(false);
            for (int i = 0; i < players.Count; i++)
            {
                int slot = players[i].PlayerIndex;
                EndRunPlayerModel model = slot < 0 ? null : slot < layout.First && slot < firstSet.Length ? firstSet[slot] : slot - layout.First < extras.Length ? extras[slot - layout.First] : null;
                if (model == null) continue;
                model.gameObject.SetActive(true);
                try { model.ApplyPlayerData(players[i].PlayerData); }
                catch (Exception e) { Plugin.L.LogWarning($"Podium statue of player {slot + 1}: {e.Message}"); }
            }
        }

        // Keeps the pedestal's foot, decal and petals on the ground under a raised set.
        static void Lift(Transform set, float raise)
        {
            for (int i = 0; i < set.childCount; i++)
            {
                var child = set.GetChild(i);
                if (!child.name.StartsWith("Pedestal")) continue;
                var mesh = child.name == "Pedestal" ? child.GetComponent<MeshRenderer>() : null;
                if (mesh == null) { child.position -= Vector3.up * raise; continue; }
                var box = mesh.bounds;
                float foot = box.min.y - raise, height = box.size.y;
                var scale = child.localScale;
                child.localScale = new Vector3(scale.x, scale.y * (height + raise) / height, scale.z);
                child.position += Vector3.up * (foot - mesh.bounds.min.y);
            }
        }

        static void Shift(Transform rig, Vector3 by)
        {
            if (rig == null || by == Vector3.zero) return;
            var before = rig.localPosition;
            rig.position += by;
            // NoiseMover writes localPosition from _startPosition (A40040, A3FDB0).
            var noise = rig.GetComponent<NoiseMover>();
            if (noise != null) noise._startPosition += rig.localPosition - before;
        }

        // Test aid: "<first> <second> <fx,fy,fz> <sx,sy,sz> <raise> [<camera x,y,z> [<look x,y,z>]]".
        internal static string Preview(string arg)
        {
            var poses = UnityEngine.Object.FindObjectOfType<RunEndPoses>();
            if (poses == null) return "no RunEndPoses in this level";
            var p = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var layout = new Layout
            {
                First = int.Parse(p[0]), Second = int.Parse(p[1]),
                FirstBy = Vec(p[2]), SecondBy = Vec(p[3]), Raise = float.Parse(p[4], CultureInfo.InvariantCulture),
                Camera = p.Length > 5 ? Vec(p[5]) : Vector3.zero, Look = p.Length > 6 ? Vec(p[6]) : Vector3.zero,
            };
            Arrange(poses, layout);
            return $"{layout.First}+{layout.Second} first {_first.position} second {_extra.transform.position} camera {(_follow != null ? _follow.position : default)}";
        }

        static Vector3 Vec(string s)
        {
            var c = s.Split(',');
            return new Vector3(float.Parse(c[0], CultureInfo.InvariantCulture), float.Parse(c[1], CultureInfo.InvariantCulture), float.Parse(c[2], CultureInfo.InvariantCulture));
        }
    }
}
