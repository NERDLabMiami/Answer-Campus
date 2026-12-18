// Creates event:/MX_GameDay, the track the Home alarm clock plays when the football game is open.
// Safe to run again: an existing event is kept (and the GUID Unity refers to) and its track rebuilt.
//
// Open the project in FMOD Studio, then from a terminal (Studio listens on port 3663):
//   nc -w 10 localhost 3663 < FMODProject2.03.09/Tools/SetupGameDayMusic.js
// It saves the project when done. Then build the banks (File > Build).

var project = studio.project;
var workspace = project.workspace;

function fail(message) { throw new Error("[SetupGameDayMusic] " + message); }

function find(entity, property, value) {
    var found = project.model[entity].findInstances().filter(function (o) { return o[property] === value; });
    return found[0] || fail("Missing " + entity + " " + value);
}

var asset = find("AudioFile", "assetPath", "SPEED.mp3");
var music = find("MixerGroup", "name", "Music");
var bank = find("Bank", "name", "MX");

var event = project.lookup("event:/MX_GameDay");
if (!event) {
    event = workspace.addEvent("MX_GameDay", false);
    event.folder = workspace.masterEventFolder;
    event.relationships.banks.add(bank);
}
event.mixerInput.output = music;

event.groupTracks.slice().forEach(function (track) { project.deleteObject(track); });
var sound = event.addGroupTrack("SPEED").addSound(event.timeline, "SingleSound", 0, asset.length);
sound.audioFile = asset;
sound.looping = false;

if (!event.isValid) fail("Invalid event");
if (!project.save()) fail("Save failed");
console.log("[SetupGameDayMusic] done " + event.id + " length " + sound.length);
