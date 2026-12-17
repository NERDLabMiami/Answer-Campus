// Sets up the mixer buses the game's volume sliders control, and the conversation music themes.
// Safe to run again: existing buses, parameter and events are reused, and theme loops are rebuilt
// from the table below.
//
// Open the project in FMOD Studio, then from a terminal (Studio listens on port 3663):
//   nc -w 10 localhost 3663 < FMODProject2.03.09/Tools/SetupConversationMusic.js
// It saves the project when done. Then build the banks (File > Build).
// (FMOD Studio 2.03.09's own -script option hangs on macOS.)
//
// This lives outside Scripts/ on purpose: FMOD Studio runs everything in there on every project open.

// event name: [opening, conflict, resolution]
var THEMES = {
    "Picnic":      ["Loop - Picnic.wav",      "Loop - Discord.wav",            "Loop - Resolution.wav"],
    "Adventure":   ["Loop - Adventure.wav",   "Loop - Adventure Interupt.wav", "Loop - Adventure.wav"],
    "Exploration": ["Loop - Exploration.wav", "Loop - Ominous.wav",            "Loop - Exploration.wav"]
};
var PHASES = ["Opening", "Conflict", "Resolution"];
var FADE_MS = 1500;

var project = studio.project;
var workspace = project.workspace;

function fail(message) { throw new Error("[SetupConversationMusic] " + message); }

function findByName(entity, name) {
    var found = project.model[entity].findInstances().filter(function (o) { return o.name === name; });
    return found.length ? found[0] : null;
}

function getBus(name, parent) {
    var bus = findByName("MixerGroup", name);
    if (!bus) {
        bus = project.create("MixerGroup");
        bus.name = name;
    }
    bus.output = parent;
    return bus;
}

var masterBus = workspace.mixer.masterBus;
var music = getBus("Music", masterBus);
var effects = getBus("Effects", masterBus);
var ambience = getBus("Ambience", effects);

function busFor(name) {
    if (/^AMB_/.test(name)) return ambience;
    if (name === "FX_Crowd" || name === "Band Countdown") return effects;
    if (/^MX_/.test(name) || name === "Study" || name === "Band Cheer" || name === "Party") return music;
    return null;
}

project.model.Event.findInstances().forEach(function (event) {
    var bus = busFor(event.name);
    if (bus) event.mixerInput.output = bus;
});

var phase = findByName("ParameterPreset", "Phase") || workspace.addGameParameter({
    name: "Phase",
    type: project.parameterType.UserEnumeration,
    min: 0,
    max: PHASES.length,
    enumerationLabels: PHASES
});

var folder = findByName("EventFolder", "Conversation");
if (!folder) {
    folder = project.create("EventFolder");
    folder.name = "Conversation";
    folder.folder = workspace.masterEventFolder;
}

var bank = findByName("Bank", "MX") || fail("No MX bank");

Object.keys(THEMES).forEach(function (name) {
    var event = project.lookup("event:/Conversation/" + name);
    if (!event) {
        event = workspace.addEvent(name, false);
        event.folder = folder;
        event.relationships.banks.add(bank);
    }
    event.mixerInput.output = music;

    // Rebuild the loops, keeping the event (and the GUID Unity refers to)
    event.groupTracks.slice().forEach(function (track) { project.deleteObject(track); });
    var parameter = event.parameters.length ? event.parameters[0] : event.addGameParameter(phase);

    THEMES[name].forEach(function (file, i) {
        var asset = project.model.AudioFile.findInstances().filter(function (a) { return a.assetPath === file; })[0]
            || fail("Missing asset " + file);
        var sound = event.addGroupTrack(PHASES[i]).addSound(parameter, "SingleSound", i, 1);
        sound.audioFile = asset;
        sound.looping = true;

        var fade = sound.addModulator("ADSRModulator", "volume");
        fade.initialValue = -80;
        fade.peakValue = 0;
        fade.sustainValue = 0;
        fade.finalValue = -80;
        fade.attackTime = FADE_MS;
        fade.holdTime = 0;
        fade.decayTime = 0;
        fade.releaseTime = FADE_MS;
    });
    if (!event.isValid) fail("Invalid event " + name);
});

if (!project.save()) fail("Save failed");
console.log("[SetupConversationMusic] done");
