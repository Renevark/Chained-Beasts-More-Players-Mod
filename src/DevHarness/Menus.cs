namespace CbDev
{
    public static class Menus
    {
        // "call CbDev.Menus.Gather <x,y,z> [spread]": puts every player in a row around a point in one frame.
        public static string Gather(string arg)
        {
            string[] p = arg.Trim().Split(' ');
            string[] v = p[0].Split(',');
            var c = System.Globalization.CultureInfo.InvariantCulture;
            var at = new UnityEngine.Vector3(float.Parse(v[0], c), float.Parse(v[1], c), float.Parse(v[2], c));
            float spread = p.Length > 1 ? float.Parse(p[1], c) : 1.1f;
            var players = UnityEngine.Object.FindObjectsOfType<Player>();
            for (int i = 0; i < players.Length; i++)
            {
                var to = at + new UnityEngine.Vector3((i - (players.Length - 1) * 0.5f) * spread, 0f, 0f);
                players[i].transform.position = to;
                var body = players[i].GetComponent<UnityEngine.Rigidbody>();
                if (body != null) { body.position = to; body.velocity = UnityEngine.Vector3.zero; }
            }
            return "moved " + players.Length;
        }

        // "call CbDev.Menus.History open": opens the codex on the run history from the main menu; "x" lists the pages.
        public static string History(string arg)
        {
            if (arg.Trim() == "open")
            {
                var codex = Singleton<UIManager>.Instance.PushMenu<UIMenuCodex>();
                if (codex == null) return "no codex";
                codex.OnHistoriesButtonPressed();
                return "opened";
            }
            var sb = new System.Text.StringBuilder();
            foreach (var page in UnityEngine.Object.FindObjectsOfType<UICodexHistoryPage>())
            {
                int shown = 0;
                var icons = page.listBeastIcons;
                for (int i = 0; icons != null && i < icons.Count; i++) if (icons[i] != null && icons[i].gameObject.activeSelf) shown++;
                sb.Append($"{page.codex?.beastHistoryData?.Length ?? -1}/{shown} ");
            }
            return sb.Length == 0 ? "no pages" : "beasts/icons shown: " + sb;
        }
    }
}
