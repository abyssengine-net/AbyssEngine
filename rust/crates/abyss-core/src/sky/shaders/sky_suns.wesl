// The suns' disks and their glare (`crate::sun`).

import abyss_core::sky::{sky, view, LUMINANCE};
import abyss_core::air::point_sunlight;

// The most the suns add: half the largest half float, 65504, so an HDR camera's target is given
// no infinity, with room left for the sky beneath and the clouds' light over them.
const BRIGHTEST_SUN: f32 = 32768.0;

// How far a glare's two falloffs reach past its disk's rim before they fall to 1/e of where they
// start, in radians: a third of a degree, and two and a half degrees.
const GLARE_NEAR: f32 = 0.0061087;
const GLARE_FAR: f32 = 0.0436332;
// A disk's exposed brightness, ten times white, past which its glare hardly grows: below it the
// glare grows as the disk's light does.
const GLARE_LEVEL: f32 = 10.0;

// The disk of each light that is a sun and its glare, as the camera's exposure sees them (see
// `crate::sun`). The disk darkens toward its rim by the Eddington approximation, (2 + 3 cos)/5 of
// its middle's light where its surface is seen at that angle, and its edge is smoothed over
// `pixel`, how far apart neighboring pixels look, in radians. Each point of a disk going through
// the air shows the light that point sends along its own way, none below the world's edge; the
// glare is the whole disk's, as the air leaves it at the camera.
fn suns(ray: vec3<f32>, pixel: f32) -> vec3<f32> {
    var lit = vec3<f32>(0.0);
    let count = u32(sky.shape.z);
    let soft = max(pixel, 1e-6);
    for (var i = 0u; i < count; i = i + 1u) {
        // A moon's disk is drawn by `moons`, and it has no glare.
        if (sky.moon[i].w > 0.5) {
            continue;
        }
        let disk = sky.disk[i];
        let toward = sky.toward[i].xyz;
        // How far from the disk's middle the ray looks, by its sine and cosine: an arccosine alone
        // loses the few thousandths of a radian a disk is across, so close to one is its cosine.
        let away = atan2(length(cross(ray, toward)), dot(ray, toward));
        let inside = 1.0 - smoothstep(disk.x - soft * 0.5, disk.x + soft * 0.5, away);
        let whole = disk.y * sky.light[i].rgb;
        if (inside > 0.0) {
            let across = min(away / max(disk.x, 1e-6), 1.0);
            let seen = sqrt(1.0 - across * across);
            var here = whole;
            if (disk.w > 0.5) {
                let sunlit = point_sunlight(view.world_position.y, ray.y, soft);
                here = disk.y * sky.source[i].rgb * sunlit;
            }
            lit += inside * (0.4 + 0.6 * seen) * here;
        }
        let beyond = max(away - disk.x, 0.0);
        let level = dot(whole, LUMINANCE);
        let glare = disk.z * (0.5 * exp(-beyond / GLARE_NEAR) + 0.08 * exp(-beyond / GLARE_FAR))
            / (1.0 + level / GLARE_LEVEL);
        lit += glare * whole;
    }
    return min(lit, vec3<f32>(BRIGHTEST_SUN));
}
