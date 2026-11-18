using UnityEngine;

public sealed partial class BomWeaponVfx
{
    private void Ring(Vector3 point, Color color, float radius, float width = .035f, float life = .35f,
        int sides = 32, float start = 0, float sweep = 360, Transform follow = null)
    {
        var points = new Vector3[sides + 1];
        for (int i = 0; i <= sides; i++)
        {
            float angle = (start + sweep * i / sides) * Mathf.Deg2Rad;
            points[i] = point + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), -.04f) * radius;
        }
        StrokePath(points, color, width, life, follow);
    }

    private void Ray(Vector3 point, Vector3 direction, Color color, float width = .035f, float life = .25f,
        Transform follow = null)
    {
        StrokePath(new[] { point, point + direction }, color, width, life, follow);
    }

    private void Sparks(Vector3 point, Color color, int count, float radius = .5f)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = (i * 360f / count + 13) * Mathf.Deg2Rad;
            Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            StrokePath(new[] { point + direction * radius * .25f, point + direction * radius },
                color, .025f, .22f, velocity: direction * .7f);
        }
    }

    private void WeaponImpact(BomWeaponId id, Vector3 p, float direction)
    {
        switch (id)
        {
            case BomWeaponId.None:
                Ring(p, Color.white, .25f, .065f);
                Ring(p, new Color(1, .8f, .35f), .45f, .025f);
                Burst(p, Color.white, 12);
                break;
            case BomWeaponId.HeavyAxe:
                Ring(p, new Color(1, .36f, .08f), .75f, .13f, .35f, 20, 20, 140);
                Sparks(p, new Color(1, .55f, .15f), 9, .8f);
                Burst(p, new Color(.8f, .25f, .08f), 24, 2.1f, .12f);
                break;
            case BomWeaponId.AssassinSword:
                Ray(p - Vector3.right * direction * .6f, Vector3.right * direction * 1.2f,
                    new Color(1, .15f, .35f), .08f);
                Ray(p + Vector3.up * .1f, Vector3.right * direction * .65f, Color.red);
                Burst(p, new Color(1, .05f, .2f), 12, 1, .045f);
                break;
            case BomWeaponId.DualSwords:
                Ray(p + new Vector3(-.4f, -.4f), new Vector3(.8f, .8f), Color.cyan, .075f);
                Ray(p + new Vector3(-.4f, .4f), new Vector3(.8f, -.8f), new Color(.2f, 1, .65f), .075f);
                Sparks(p, Color.cyan, 6);
                break;
            case BomWeaponId.FrankGreatsword:
                Ring(p, new Color(.3f, .65f, 1), .85f, .11f, .4f, 26, -70, 150);
                Ring(p, Color.white, .73f, .025f, .25f, 24, -70, 150);
                Burst(p, new Color(.4f, .7f, 1), 20, 1.7f);
                break;
            case BomWeaponId.Katana:
                Ring(p, new Color(1, .4f, .8f), .65f, .025f, .22f, 32, -60, 230);
                Ray(p - new Vector3(.65f, .25f), new Vector3(1.3f, .5f), Color.white, .025f, .18f);
                Burst(p, new Color(1, .55f, .85f), 14, 1.1f, .035f);
                break;
            case BomWeaponId.Spear:
                Vector3 tip = Vector3.right * direction * .7f;
                Ray(p - tip, tip * 2, Color.cyan, .04f);
                Ray(p + tip, new Vector3(-direction * .25f, .2f), Color.white, .035f);
                Ray(p + tip, new Vector3(-direction * .25f, -.2f), Color.white, .035f);
                Ring(p, Color.cyan, .2f, .025f, .2f);
                break;
            case BomWeaponId.SwordShield:
                Ring(p, new Color(.4f, .8f, 1), .6f, .075f, .45f, 6, 30);
                Ring(p, new Color(1, .8f, .25f), .42f, .035f, .3f, 6, 30);
                Sparks(p, new Color(1, .8f, .4f), 6);
                break;
            case BomWeaponId.GunSword:
                Vector3 muzzle = Body(attacker);
                Sparks(muzzle, new Color(1, .6f, .12f), 5, .25f);
                StrokePath(new[] { muzzle, p }, new Color(1, .82f, .35f), .025f, .1f);
                Ring(p, new Color(.4f, .8f, 1), .55f, .06f, .22f, 16, -40, 140);
                Burst(p, new Color(1, .65f, .1f), 18, 2);
                break;
            case BomWeaponId.ExecutionGreatsword:
                Ring(p, new Color(.7f, .25f, 1), .9f, .09f, .5f, 8, 22.5f);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 d = Quaternion.Euler(0, 0, i * 90 + 20) * Vector3.up;
                    StrokePath(new[] { p, p + d * .35f, p + d * .5f + Vector3.right * .12f, p + d },
                        new Color(.8f, .45f, 1), .05f, .3f);
                }
                Burst(p, new Color(.65f, .2f, 1), 28, 2.4f, .1f);
                break;
        }
    }
}
