import unittest
from clip_events import index_clip


def frame(i, second):
    stamp = "2026-12-02T18:42:" + second + "Z"
    return {"frame": i, "unityFrame": 500 + i, "utc": stamp}


def event(who, second, phase):
    return {"id": who, "kind": "transit", "utc": frame(0, second)["utc"], "episode": 13,
            "t": 744.4433, "data": {"phase": phase, "door": "Factory"}}


class ClipEvents(unittest.TestCase):
    def test_on_camera_kick_survives_later_timeout(self):
        events = [event("Birimbecas", "51.459", "entry-native-breach-observed"),
                  event("other", "51.459", "entry-native-breach-observed"),
                  event("Birimbecas", "55.625", "entry-crossing-timeout")]
        frames = [frame(0,"40.234"), frame(1,"51.432"), frame(2,"51.471"), frame(3,"52.244")]
        hits = index_clip("shot","Birimbecas",frames,events)
        self.assertEqual(len(hits), 1)
        self.assertEqual((hits[0]["phase"], hits[0]["frame"], hits[0]["clipSeconds"]),
                         ("entry-native-breach-observed", 2, 11.225))

    def test_gap_or_duplicate_render_does_not_count_as_recorded(self):
        events = [event("A","51.459","entry-selected")]
        self.assertFalse(index_clip("c","A",[frame(0,"40.234"),frame(1,"52.245")],events))
        with self.assertRaises(ValueError):
            index_clip("c","A",[frame(0,"40.234"),frame(0,"52.245")],events)

    def test_native_jump_is_indexed_for_the_followed_actor_and_a_real_door(self):
        def jump(actor, time, action, door=52):
            row = event(actor, time, "")
            row.update(kind="door-action", data={"action": action, "door": door})
            return row

        frames = [frame(0, "40.000"), frame(1, "49.370"), frame(2, "50.570")]
        events = [jump("boy", "49.370", "door.jumpOut"), jump("other", "49.370", "door.jumpOut"),
                  jump("boy", "49.370", "door.jumpBack", -1), jump("boy", "50.570", "door.jumpBack"),
                  jump("boy", "51.000", "door.jumpBack")]
        hits = index_clip("test-clip", "boy", frames, events)
        self.assertEqual([(h["phase"], h["door"], h["frame"]) for h in hits],
                         [("door.jumpOut", 52, 1), ("door.jumpBack", 52, 2)])
