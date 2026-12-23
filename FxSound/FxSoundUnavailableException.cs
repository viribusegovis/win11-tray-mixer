using System;

namespace Mixer.FxSound;

/// <summary>FxSound cannot be controlled, so its device should behave like any other output.</summary>
internal sealed class FxSoundUnavailableException(string message, Exception? cause) : Exception(message, cause);
