using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Writes the editor's changes into the world, done or undone: each kind of change posted to the
/// engine thread as the world takes it, with what it made, took or copied kept for the undo.
/// </summary>
internal sealed class ChangeWriter
{
    private readonly EditorViewModel _editor;
    private readonly IEngineGateway _engine;
    private readonly WorldInspector _inspector;

    /// <summary>
    /// While the changes of a <see cref="ManyChange"/> are posted, what each will make or bring back,
    /// to pick all of it together once a capture has it; null otherwise.
    /// </summary>
    private List<Func<ulong>>? _gathering;

    internal ChangeWriter(EditorViewModel editor, IEngineGateway engine, WorldInspector inspector)
    {
        _editor = editor;
        _engine = engine;
        _inspector = inspector;
    }

    /// <summary>Posts one of the two writes a change carries. Interface thread.</summary>
    /// <remarks>
    /// Every entity a change names is looked up again on the engine thread, as it is written: one a
    /// creation made may have been made again since, as another; see <see cref="MadeEntity"/>.
    /// </remarks>
    internal void Post(Change change, bool forward)
    {
        switch (change)
        {
            case FieldChange field:
                FieldEdit value = forward ? field.After : field.Before;
                _engine.Post(world => _inspector.Apply(world, value with { Entity = _editor.Now(value.Entity) }));
                break;

            // A material read out of a material file is saved to it as it is written, and found by
            // the file's path.
            case SurfaceChange surface:
                MaterialEdit described = forward ? surface.After : surface.Before;
                _engine.Post(world =>
                {
                    MaterialEdit now = described with { Material = Filed(world, surface.File, described.Material) };
                    _inspector.Apply(world, now);
                    _editor.Saver.Save(world, now.Material);
                });
                break;

            case ShaderValueChange shaded:
                ShaderValueEdit words = forward ? shaded.After : shaded.Before;
                _engine.Post(world =>
                {
                    ShaderValueEdit now = words with { Material = Filed(world, shaded.File, words.Material) };
                    _inspector.Apply(world, now);
                    _editor.Saver.Save(world, now.Material);
                });
                break;

            case ShaderDrawChange redrawn:
                ShaderDrawEdit drawing = forward ? redrawn.After : redrawn.Before;
                _engine.Post(world =>
                {
                    ShaderDrawEdit now = drawing with { Material = Filed(world, redrawn.File, drawing.Material) };
                    _inspector.Apply(world, now);
                    _editor.Saver.Save(world, now.Material);
                });
                break;

            // The file written whole and read again: what it runs may be another kind of material
            // now, which only reading it again can make it.
            case MaterialFileChange filed:
                string text = forward ? filed.After : filed.Before;
                _engine.Post(world => Quietly(() => Reread(world, filed.Path, text)));
                _editor.RequestCapture();
                break;

            // The controller written whole, shown as it is now, and read again by every animator
            // naming it.
            // The game's actions written whole and told to the world, a playing game keeping its players'.
            case InputFileChange input:
                _editor.Input.Write(forward ? input.After : input.Before);
                break;

            // A page of settings code declares, its file written whole and told to the world.
            case SettingsFileChange settled:
                _editor.SettingsPages.Apply(settled, forward);
                break;

            // The game's localization, its settings or a string table, written whole and told to the world.
            case LocalizationChange localized:
                _editor.Localization.Apply(localized, forward);
                break;

            // A data asset's file written whole, read again the next time a game asks for it.
            case DataAssetFileChange data:
                _editor.WriteDataAsset(data.Path, forward ? data.After : data.Before);
                break;

            // A localized asset's file written whole, and the worlds told the file each language shows.
            case LocalizedFileChange localized:
                _editor.WriteLocalized(localized.Path, forward ? localized.After : localized.Before);
                break;

            // Files written whole by a UI document's inspector or the Style Sheets panel, written again,
            // and the document and the sheets read again.
            case FilesChange files:
                foreach (FileText file in files.Files)
                {
                    File.WriteAllText(file.File, forward ? file.After : file.Before);
                }

                (_editor.Inspector.File as UiDocumentFileViewModel)?.Reread();
                _editor.StyleSheets.Reread();
                break;

            case ControllerFileChange controlled:
                if (_editor.Animator.Write(controlled.Path, forward ? controlled.After : controlled.Before))
                {
                    _engine.Post(world => Quietly(() => EditorViewModel.Reload(world, controlled.Path)));
                }

                _editor.AnimationWindow.Saved(controlled.Path);
                break;

            // The clip written whole, shown as it is now, and read again into every clip loaded of it.
            case AnimationClipFileChange clipped:
                if (_editor.AnimationWindow.Write(clipped.Path, forward ? clipped.After : clipped.Before))
                {
                    _editor.ReloadClip(clipped.Path);
                }

                break;

            // A terrain's file written whole and handed to the world, every Terrain naming it drawn as
            // written; one it had not named before is left as it is.
            case TerrainFileChange terrain:
                if ((forward ? terrain.After : terrain.Before) is { } written)
                {
                    _engine.Post(world => _editor.Terrains.Rewrite(world, terrain.Path, written));
                }

                _editor.RequestCapture();
                break;

            // The stroke's rectangle put back into the terrain the world holds, which draws only it
            // again, and the file written whole.
            case TerrainStrokeChange stroke:
                byte[] region = forward ? stroke.After : stroke.Before;
                _engine.Post(world => _editor.TerrainPainting.Replay(world, stroke.Path, region));
                _editor.RequestCapture();
                break;

            // The render texture's file written whole, and its picture made again as it now says.
            case RenderTextureFileChange texture:
                _editor.WriteRenderTexture(texture.Path, forward ? texture.After : texture.Before);
                break;

            case AssignChange assigned:
                _engine.Post(world => Quietly(() => Assign(world, assigned, forward)));
                _editor.RequestCapture();
                break;

            case MeshChange meshed:
                _engine.Post(world => Quietly(() => GiveMesh(world, meshed, forward)));
                _editor.RequestCapture();
                break;

            // The whole world as the command found it or left it, what came back as others followed
            // as what Stop brings back is.
            case ToolChange tool:
                ulong camera = _editor.CameraEntity;
                _engine.Post(world => _editor.Respawned(tool.Kept.Swap(world, camera != 0 ? [camera] : []).Respawned));
                _editor.RequestCapture();
                break;

            // The whole component, as its handle left it or as it was before.
            case SceneEditChange edited:
                byte[] bytes = forward ? edited.After : edited.Before;
                _engine.Post(world => Quietly(() =>
                {
                    world.WriteComponent(_editor.Now(edited.Entity), edited.Component, 0, bytes);
                }));
                break;

            // All of them in one piece of work, so no frame sees half of them.
            case FieldsChange many:
                IReadOnlyList<FieldEdit> values = forward ? many.After : many.Before;
                _engine.Post(world =>
                {
                    foreach (FieldEdit value in values)
                    {
                        _inspector.Apply(world, value with { Entity = _editor.Now(value.Entity) });
                    }
                });
                break;

            // Each transform whole, as the handle wrote it, all of them at once; and the inspector
            // shown what they hold now on the next frame, rather than at the next tick.
            case TransformChange handled:
                IReadOnlyList<Placed> placed = forward ? handled.After : handled.Before;
                _engine.Post(world => world.SetTransforms([.. placed.Select(each => each with { Entity = _editor.Now(each.Entity) })]));
                _editor.RequestCapture();
                break;

            // A component on and off, which changes what the entity is: asked for a capture at
            // once, so the panel shows it the frame after rather than a tenth of a second later.
            case AddComponentChange added when forward:
                _engine.Post(world => Quietly(() => Add(world, added with { Entity = _editor.Now(added.Entity) })));
                _editor.RequestCapture();
                break;

            case AddComponentChange added:
                _engine.Post(world => Quietly(() =>
                {
                    ulong entity = _editor.Now(added.Entity);

                    // What the add put on, in the order it did, and then what Bevy has worked out
                    // since that was not there before - see AddedComponents.
                    foreach (ComponentId brought in added.Brought.Ids)
                    {
                        world.RemoveComponent(entity, brought);
                    }

                    foreach (ComponentId since in world.ComponentsOf(entity))
                    {
                        if (!added.Brought.HadBefore(since) && (world.TraitsOf(since) & ComponentTraits.Computed) != 0)
                        {
                            world.RemoveComponent(entity, since);
                        }
                    }
                }));
                _editor.RequestCapture();
                break;

            case RemoveComponentChange removed when forward:
                _engine.Post(world => Quietly(() =>
                {
                    ulong entity = _editor.Now(removed.Entity);
                    world.TakeComponents(entity, [.. removed.Components], removed.Token);

                    foreach (ComponentId along in removed.Along)
                    {
                        world.RemoveComponent(entity, along);
                    }
                }));
                _editor.RequestCapture();
                break;

            case RemoveComponentChange removed:
                _engine.Post(world => Quietly(() => world.PutBackComponents(_editor.Now(removed.Entity), removed.Token)));
                _editor.RequestCapture();
                break;

            // Each set back where it is, what it held kept under the token; undone, that is put back
            // over it. Done again, it is kept anew: what the undo put back.
            case ResetComponentChange reset when forward:
                _engine.Post(world => Quietly(() => world.ResetComponents(_editor.Now(reset.Entity), [.. reset.Components], reset.Token)));
                _editor.RequestCapture();
                break;

            case ResetComponentChange reset:
                _engine.Post(world => Quietly(() => world.UndoReset(_editor.Now(reset.Entity), reset.Token)));
                _editor.RequestCapture();
                break;

            // An entity gone by the time either arrives is not an error: the next capture says so.
            // Asked for at once, so a row renamed where it is reads its new name the frame after.
            case NameChange named:
                string? name = forward ? named.After : named.Before;
                _engine.Post(world => Quietly(() => world.SetEntityName(_editor.Now(named.Entity), name)));
                _editor.RequestCapture();
                break;

            // The element filled from the string it says on that side, or its own words again.
            case LocalizeChange localized:
                StringKey? said = forward ? localized.After : localized.Before;
                _engine.Post(world => Quietly(() =>
                {
                    UiElement element = world.Ui.ElementOf(_editor.Now(localized.Entity));
                    if (said is { } key)
                    {
                        element.Localize(key);
                    }
                    else
                    {
                        element.Unlocalize();
                    }
                }));
                _editor.RequestCapture();
                break;

            case ActiveChange switched:
                bool active = forward ? switched.After : switched.Before;
                _engine.Post(world => Quietly(() => world.SetActive(_editor.Now(switched.Entity), active)));
                break;

            // Undone where it had none, its Visibility is taken off again.
            case VisibilityChange seen:
                EntityVisibility? visibility = forward ? seen.After : seen.Before;
                _engine.Post(world => Quietly(() => world.SetVisibility(_editor.Now(seen.Entity), visibility)));
                break;

            // What was under it, put on its layer too, is given back the layer each was on, found
            // the first time it was done.
            case LayerChange layered:
                _engine.Post(world =>
                {
                    if (forward)
                    {
                        layered.Were.Layers ??= layered.Below.ToDictionary(id => id, id => Layer(world, _editor.Now(id)));
                        Quietly(() => world.SetLayer(_editor.Now(layered.Entity), layered.After));
                        foreach (ulong below in layered.Below)
                        {
                            Quietly(() => world.SetLayer(_editor.Now(below), layered.After));
                        }
                    }
                    else
                    {
                        Quietly(() => world.SetLayer(_editor.Now(layered.Entity), layered.Before));
                        foreach ((ulong below, int was) in layered.Were.Layers ?? [])
                        {
                            Quietly(() => world.SetLayer(_editor.Now(below), was));
                        }
                    }
                });
                break;

            // Done the first time with where it is in the world kept, and what that made recorded;
            // after that, undone and done again to exactly what was recorded. See MovedFrom.
            case MoveChange moved:
                _engine.Post(world => Quietly(() => Move(world, moved, forward)));
                _editor.RequestCapture();
                break;

            // By name, never at an offset: an enum's fields sit wherever its variant puts them.
            case ChoiceChange chosen:
                string json = forward ? chosen.After : chosen.Before;
                _engine.Post(world => Quietly(() =>
                {
                    ulong entity = _editor.Now(chosen.Entity);

                    // A sprite's size: what follows it on the entity, as the plugins say, from the
                    // size it was drawn at to the size it is now, however the change says it.
                    bool resized = chosen.Path == SpriteSizeRow.Path && world.NameOf(chosen.Component) == SpriteSizeRow.Component;
                    Vector2 from = resized ? DrawnSize(world, entity) : default;
                    world.SetChoice(entity, chosen.Component, chosen.Path, json);
                    if (resized)
                    {
                        world.FollowSpriteResize(entity, from, DrawnSize(world, entity));
                    }
                }));
                break;

            // Made, and picked once a capture has it; or taken out of the world again.
            // A control's rules written to the theme as it is made, and taken away as it is undone.
            case CreateChange created when forward:
                if (created.Styled is { } styled)
                {
                    _editor.Restyle(styled, forward: true);
                }

                _engine.Post(world => Quietly(() => Make(world, created)));
                PickWhen(() => created.Made.Entity);
                _editor.RequestCapture();
                break;

            case CreateChange created:
                _engine.Post(world => Quietly(() => Unmake(world, created)));
                if (created.Styled is { } unstyled)
                {
                    _editor.Restyle(unstyled, forward: false);
                }

                _editor.RequestCapture();
                break;

            // Taken out of the world with what is under it; or put back where it was, and picked
            // once a capture has it, since it is what was being looked at when it went.
            case DeleteChange deleted when forward:
                _engine.Post(world => Quietly(() => Delete(world, deleted)));
                _editor.RequestCapture();
                break;

            case DeleteChange deleted:
                _engine.Post(world => Quietly(() => PutBack(world, deleted.Token, deleted.Taken)));
                PickWhen(() => deleted.Taken.Back);
                _editor.RequestCapture();
                break;

            // Its entities made the scene's own, and what that took and gave remembered; undone,
            // given back, so it is the instance it was.
            // Taken back the first time, which learns what the instance was and is; built again of
            // the one or the other after that, the entities it made named as what they were.
            case RevertChange reverting:
                AssetDatabase revertIn = _editor.Project.Database;
                SceneWriting revertAs = _editor.Writing();
                _engine.Post(world => Quietly(() =>
                {
                    var prefabs = new PrefabFolder(revertIn);
                    PrefabRefreshed rebuilt;
                    try
                    {
                        if (reverting.Reverted.Done is { } done)
                        {
                            rebuilt = PrefabRefresh.Rebuild(world, _editor.Now(done.Root), forward ? done.After : done.Before, revertIn, prefabs);
                        }
                        else if (forward && SceneFile.Revert(world, _editor.Now(reverting.Entity), reverting.Component, reverting.Field, revertIn, prefabs, revertAs) is { } first)
                        {
                            reverting.Reverted.Done = first;
                            rebuilt = first.Rebuilt;
                        }
                        else
                        {
                            return;
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SceneFormatException)
                    {
                        // A prefab that cannot be read now: the instance stays as it is.
                        return;
                    }

                    _editor.Respawned(rebuilt.Remade);
                }));
                _editor.RequestCapture();
                break;

            // As a value's own Revert is, for what the Overrides list takes back.
            case RevertOverrideChange overridden:
                AssetDatabase overriddenIn = _editor.Project.Database;
                SceneWriting overriddenAs = _editor.Writing();
                _engine.Post(world => Quietly(() =>
                {
                    var prefabs = new PrefabFolder(overriddenIn);
                    PrefabRefreshed rebuilt;
                    try
                    {
                        if (overridden.Reverted.Done is { } done)
                        {
                            rebuilt = PrefabRefresh.Rebuild(world, _editor.Now(done.Root), forward ? done.After : done.Before, overriddenIn, prefabs);
                        }
                        else if (forward && SceneFile.Revert(world, _editor.Now(overridden.Root), _editor.Moved(overridden.Item), overriddenIn, prefabs, overriddenAs) is { } first)
                        {
                            overridden.Reverted.Done = first;
                            rebuilt = first.Rebuilt;
                        }
                        else
                        {
                            return;
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SceneFormatException)
                    {
                        return;
                    }

                    _editor.Respawned(rebuilt.Remade);
                }));
                _editor.RequestCapture();
                break;

            // Read the first time, which learns what the prefab's file held and is to hold; the file
            // written, and the scene's instances brought up to date with it as the interface hears.
            // Undone, the instance is built again with what it did once they are.
            case ApplyChange applying:
                AssetDatabase applyIn = _editor.Project.Database;
                SceneWriting applyAs = _editor.Writing();
                _engine.Post(world => Quietly(() =>
                {
                    var prefabs = new PrefabFolder(applyIn);
                    PrefabApplied? done = applying.Applied.Done;
                    try
                    {
                        if (done is null)
                        {
                            done = forward ? SceneFile.ApplyTo(world, _editor.Now(applying.Root), _editor.Moved(applying.Item), applying.Into, applyIn, prefabs, applyAs) : null;
                            if (done is null)
                            {
                                return;
                            }

                            applying.Applied.Done = done;
                        }

                        File.WriteAllText(done.File, forward ? done.After : done.Before);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SceneFormatException)
                    {
                        return;
                    }

                    _editor.Prefabs.Written(forward ? null : later => Quietly(() =>
                    {
                        _editor.Respawned(PrefabRefresh.Rebuild(later, _editor.Now(applying.Root), done.Instance, applyIn, new PrefabFolder(applyIn)).Remade);
                    }));
                }));
                _editor.RequestCapture();
                break;

            case UnpackChange unpacked when forward:
                _engine.Post(world => Quietly(() =>
                {
                    unpacked.Unpacked.Done = PrefabUnpack.Unpack(
                        world, _editor.Now(unpacked.Entity), unpacked.Completely, new PrefabFolder(_editor.Project.Database));
                }));
                _editor.RequestCapture();
                break;

            case UnpackChange unpacked:
                _engine.Post(world => Quietly(() =>
                {
                    if (unpacked.Unpacked.Done is { } done)
                    {
                        PrefabUnpack.Repack(world, _editor.Now(unpacked.Entity), done, _editor.Now);
                    }
                }));
                _editor.RequestCapture();
                break;

            // Copied beside what it copies the first time, and put back where it was after that; and
            // picked once a capture has it, as a creation is. Undone, the copy is taken out, as a
            // delete takes an entity out.
            case DuplicateChange duplicated when forward:
                _engine.Post(world => Quietly(() =>
                {
                    if (duplicated.Copy.Done)
                    {
                        Recopy(world, duplicated.Token, duplicated.Copy);
                    }
                    else
                    {
                        Copy(world, duplicated);
                    }
                }));
                PickWhen(() => duplicated.Copy.Entity);
                _editor.RequestCapture();
                break;

            case DuplicateChange duplicated:
                _engine.Post(world => Quietly(() => Uncopy(world, duplicated.Token, duplicated.Copy)));
                _editor.RequestCapture();
                break;

            // What was copied, pasted the first time and put back where it was after that, and picked
            // once a capture has it; undone, the copy is taken out, as a duplicate's is.
            case PasteChange pasted when forward:
                _engine.Post(world => Quietly(() =>
                {
                    if (pasted.Copy.Done)
                    {
                        Recopy(world, pasted.Token, pasted.Copy);
                    }
                    else
                    {
                        Paste(world, pasted);
                    }
                }));
                PickWhen(() => pasted.Copy.Entity);
                _editor.RequestCapture();
                break;

            case PasteChange pasted:
                _engine.Post(world => Quietly(() => Uncopy(world, pasted.Token, pasted.Copy)));
                _editor.RequestCapture();
                break;

            // Each in turn, and undone the other way round; what they make or bring back is picked
            // together once a capture has all of it.
            case ManyChange many:
                List<Func<ulong>> picks = [];
                _gathering = picks;
                try
                {
                    foreach (Change each in forward ? many.Changes : many.Changes.Reverse())
                    {
                        Post(each, forward);
                    }
                }
                finally
                {
                    _gathering = null;
                }

                if (picks.Count > 0)
                {
                    _editor.PickOnceCaptured(picks);
                }

                break;

            default:
                throw new System.Diagnostics.UnreachableException($"{change.GetType().Name} is a change the editor does not post: give it a case here.");
        }
    }

    /// <summary>
    /// Makes what a creation asked for, where it asked, and records what it made; done again, it is
    /// another entity, and everything that named the one it was names this one. Engine thread.
    /// </summary>
    /// <remarks>
    /// Under a parent the world will not have it under any more, it is made at the top rather than
    /// not at all; the capture after it shows where it went.
    /// </remarks>
    private bool Make(World world, CreateChange created)
    {
        if (_editor.Maker is not { } make)
        {
            return false;
        }

        ulong parent = _editor.Now(created.To.Parent);
        ulong entity = make(world, created.What.Document(created.Called, parent == 0, created.At));
        if (entity == 0)
        {
            return false;
        }

        // What a plugin's item gives what it makes, before it is placed, so it goes with it.
        if (created.What.Fill is { } fill)
        {
            try
            {
                fill(world, entity);
            }
            catch (Exception failed) when (failed is not OutOfMemoryException)
            {
                Log.Write(LogSeverity.Warning, "editor", $"{created.Called} could not be filled by the plugin that made it: {failed.Message}");
            }
        }

        if (parent != 0 || created.To.Before != 0)
        {
            try
            {
                world.Place(entity, parent, _editor.Now(created.To.Before), keepWorld: false);
            }
            catch (AbyssException refused) when (refused.Status is AbyssStatus.InvalidPlacement or AbyssStatus.EntityNotFound)
            {
                // Left where it was made, at the top.
            }
        }

        // What it was made as before, or what that has been made again as since - brought back by
        // an undone delete - is this now.
        if (created.Made.Record(entity) is not 0 and ulong was && _editor.Now(was) is ulong last && last != entity)
        {
            _editor.Remade(last, entity);
        }

        return true;
    }

    /// <summary>Takes what a creation made out of the world, and what is under it with it. Engine thread.</summary>
    private bool Unmake(World world, CreateChange created)
    {
        ulong entity = _editor.Now(created.Made.Entity);
        if (entity == 0)
        {
            return false;
        }

        created.Made.Gone();

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(entity);
        world.Apply(commands);
        return true;
    }

    /// <summary>
    /// Takes a deleted entity and what is under it out of the world, kept by the engine to be put
    /// back, and records where it was. Engine thread.
    /// </summary>
    /// <remarks>
    /// What the engine could not keep is said once, the first time, since an undo brings the entity
    /// back without it: a Rust component that owns something and is not reflected. Refused for the
    /// engine's own, which the hierarchy never offers, and kept quiet, as a despawn is.
    /// </remarks>
    private bool Delete(World world, DeleteChange deleted)
    {
        bool first = !deleted.Taken.Done;

        if (Take(world, _editor.Now(deleted.Entity), deleted.Token, deleted.Taken) is not { } kept)
        {
            return false;
        }

        if (first && kept.Unkept.Count > 0)
        {
            Log.Write(
                LogSeverity.Warning,
                "editor",
                $"{deleted.Title} is deleted, and an undo brings it back without what {string.Join(", ", kept.Unkept)} " +
                "held, which cannot be kept: a Rust component that owns something and is not reflected");
        }

        return true;
    }

    /// <summary>
    /// Takes an entity and what is under it out of the world, kept under <paramref name="token"/>,
    /// and records in <paramref name="taken"/> where it was and what it carried. Engine thread.
    /// </summary>
    /// <returns>What the engine kept, or null for the engine's own, which it does not take.</returns>
    private static TakenReport? Take(World world, ulong entity, ulong token, DeletedEntity taken)
    {
        TakenEntities went;
        try
        {
            went = world.TakeEntities(entity, token);
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return null;
        }

        TakenReport kept = world.ReportTaken(token);
        taken.Record(went.Was, kept.Components);
        return kept;
    }

    /// <summary>
    /// Puts what is kept under <paramref name="token"/> back, each as another entity, where it was:
    /// under its parent before the sibling it came before, last there if that sibling has gone since,
    /// and last at the top if the parent has. Everything that named them names these. Engine thread.
    /// </summary>
    /// <returns>The entity the one taken first is back as, or zero when nothing is kept.</returns>
    private ulong PutBack(World world, ulong token, DeletedEntity taken)
    {
        IReadOnlyList<(ulong Was, ulong Is)> back = world.PutBackEntities(token);
        if (back.Count == 0)
        {
            return 0;
        }

        foreach ((ulong was, ulong now) in back)
        {
            _editor.Remade(was, now);
        }

        // What a component of the scene's names among them, a joint's other body, names them again;
        // and what they name that came back before them, as another of several deleted together
        // does as the undo puts them back one after another, is named as it is now.
        world.Repoint(back);
        if (_editor.RemadeCount > back.Count)
        {
            world.Repoint([.. _editor.RemadeNow()], [.. back.Select(pair => pair.Is)]);
        }

        ulong entity = back[0].Is;
        PlaceNearest(world, entity, taken.Was);
        taken.Returned(entity);
        return entity;
    }

    /// <summary>
    /// Puts <paramref name="entity"/> where <paramref name="place"/> says, as it is now, or last under
    /// its parent if the sibling it goes before has gone, or last at the top if the parent has; with
    /// <paramref name="keepWorld"/>, where it is in the world stays.
    /// </summary>
    private void PlaceNearest(World world, ulong entity, Placement place, bool keepWorld = false)
    {
        foreach (Placement at in (Placement[])[new(_editor.Now(place.Parent), _editor.Now(place.Before)), new(_editor.Now(place.Parent), 0), new(0, 0)])
        {
            try
            {
                world.Place(entity, at.Parent, at.Before, keepWorld);
                return;
            }
            catch (AbyssException refused) when (refused.Status is AbyssStatus.InvalidPlacement or AbyssStatus.EntityNotFound)
            {
                // Somewhere nearer the top, then.
            }
        }
    }

    /// <summary>
    /// Copies an entity and what is under it, puts the copy right after it among its siblings, names it,
    /// and records it. Engine thread.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The engine keeps the entities where they are and puts what it kept back as new entities, which is
    /// the copy; what it kept is released at once. A copy does not keep the name a scene file knows its
    /// original by, except inside a copied prefab instance, and a save gives it its own; see
    /// <see cref="SceneFile.Copied"/>.
    /// </para>
    /// <para>
    /// What the engine could not keep is logged, since the copy is made without it: a Rust component that
    /// owns data and is not reflected. The engine's own entities are refused quietly, as a despawn is;
    /// the hierarchy never offers them.
    /// </para>
    /// </remarks>
    private bool Copy(World world, DuplicateChange duplicated)
    {
        TakenEntities kept;
        try
        {
            kept = world.KeepEntities(_editor.Now(duplicated.Entity), duplicated.Token);
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return false;
        }

        IReadOnlyList<(ulong Was, ulong Is)> copies;
        TakenReport report;
        try
        {
            copies = world.PutBackEntities(duplicated.Token);
            report = world.ReportTaken(duplicated.Token);
        }
        finally
        {
            world.ForgetEntities(duplicated.Token);
        }

        if (copies.Count == 0)
        {
            return false;
        }

        ulong copy = copies[0].Is;
        SceneFile.Copied(world, [.. copies.Select(pair => pair.Is)]);

        // Right after what it copies, or before the copy of the one after it duplicated with it; see
        // DuplicateChange.Before.
        PlaceNearest(world, copy, duplicated.Before is { Entity: not 0 } next ? new Placement(kept.Was.Parent, next.Entity) : kept.Was);

        if (duplicated.Called is { } called)
        {
            world.SetEntityName(copy, called);
        }

        duplicated.Copy.Made(copy);

        if (report.Unkept.Count > 0)
        {
            Log.Write(
                LogSeverity.Warning,
                "editor",
                $"{duplicated.Title} is duplicated without what {string.Join(", ", report.Unkept)} held, which " +
                "cannot be copied: a Rust component that owns something and is not reflected");
        }

        return true;
    }

    /// <summary>
    /// Takes the copy a duplicate or a paste made out of the world, kept under <paramref name="token"/>
    /// to be put back. Engine thread.
    /// </summary>
    private bool Uncopy(World world, ulong token, CopiedEntity copied)
    {
        ulong copy = _editor.Now(copied.Entity);
        if (copy == 0 || Take(world, copy, token, copied.Taken) is null)
        {
            return false;
        }

        copied.Gone();
        return true;
    }

    /// <summary>
    /// Puts the copy a duplicate or a paste made back where it was, as a delete's undo does. Engine
    /// thread.
    /// </summary>
    private bool Recopy(World world, ulong token, CopiedEntity copied)
    {
        ulong copy = PutBack(world, token, copied.Taken);
        if (copy == 0)
        {
            return false;
        }

        copied.Made(copy);
        return true;
    }

    /// <summary>
    /// Keeps what was copied, as it is now, and records where it was and what it carried. Engine
    /// thread.
    /// </summary>
    /// <remarks>
    /// What the engine could not keep is said, since a paste is made without it: a Rust component that
    /// owns something and is not reflected. Refused for the engine's own, which the hierarchy never
    /// offers, and kept quiet, as a despawn is: nothing is pasted then.
    /// </remarks>
    internal bool Keep(World world, Clipboard copied)
    {
        TakenEntities kept;
        try
        {
            kept = world.KeepEntities(_editor.Now(copied.Entity), copied.Token);
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return false;
        }

        TakenReport report = world.ReportTaken(copied.Token);
        copied.Record(kept.Was, report.Components);

        if (report.Unkept.Count > 0)
        {
            Log.Write(
                LogSeverity.Warning,
                "editor",
                $"{copied.Title} is copied without what {string.Join(", ", report.Unkept)} held, which " +
                "cannot be copied: a Rust component that owns something and is not reflected");
        }

        return true;
    }

    /// <summary>
    /// Puts a copy of what was copied where a paste asked, names it and records it. Engine thread.
    /// </summary>
    /// <remarks>
    /// Kept to where it is in the world, it is put under what the entity copied was under first, so
    /// that where it is in the world is where that was, as its transform says under it; then moved.
    /// Each copy leaves behind the name a scene file knows its original by, as a duplicate's does;
    /// see <see cref="SceneFile.Copied"/>.
    /// </remarks>
    private bool Paste(World world, PasteChange pasted)
    {
        IReadOnlyList<(ulong Was, ulong Is)> copies = world.PutBackEntities(pasted.From.Token);
        if (copies.Count == 0)
        {
            return false;
        }

        ulong copy = copies[0].Is;
        SceneFile.Copied(world, [.. copies.Select(pair => pair.Is)]);

        if (pasted.KeepWorld)
        {
            PlaceNearest(world, copy, new Placement(pasted.From.Was.Parent, 0));
        }

        PlaceNearest(world, copy, new Placement(pasted.Parent, 0), pasted.KeepWorld);

        if (pasted.Called is { } called)
        {
            world.SetEntityName(copy, called);
        }

        // At the top, into the scene it was pasted in rather than the one it was copied from, which
        // may be closed since; under an entity it is in that one's.
        if (pasted.Parent == 0 && (pasted.Into ?? _editor.MadeIn?.Invoke()) is { } into && world.SceneOf(copy) != into)
        {
            IntoScene(world, copy, into);
        }

        pasted.Copy.Made(copy);
        return true;
    }

    /// <summary>Puts an entity with no parent, and everything under it, in <paramref name="scene"/>, or in none. Engine thread.</summary>
    private static void IntoScene(World world, ulong entity, SceneId scene)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.MoveToScene(entity, scene);
        world.Apply(commands);
    }

    /// <summary>The size an entity's sprite is drawn at: the size it is given, or its image's; nothing for one with no sprite. Engine thread.</summary>
    private static Vector2 DrawnSize(World world, ulong entity) =>
        world.Placements([entity]) is [var placed] ? placed.SpriteSize : default;

    /// <summary>
    /// Puts a component on, and records what the entity gained - the component, and whatever Bevy
    /// brought with it - so that undoing takes off exactly that. Engine thread.
    /// </summary>
    private static bool Add(World world, AddComponentChange added)
    {
        if (world.ComponentByName(added.Component) is not { } component)
        {
            return false;
        }

        HashSet<uint> before = [.. world.ComponentsOf(added.Entity).Select(id => id.Value)];

        if (!world.AddComponent(added.Entity, component))
        {
            return false;
        }

        // What it starts as other than its default; one the engine refuses leaves the default.
        foreach ((string path, string value) in added.Choices ?? [])
        {
            try
            {
                world.SetChoice(added.Entity, component, path, value);
            }
            catch (AbyssException)
            {
            }
        }

        // What the plugins fill it with from the entity: a collider the size of its sprite.
        world.FillAddedInEditor(added.Entity, component);

        added.Brought.Record(before, [.. world.ComponentsOf(added.Entity).Where(id => !before.Contains(id.Value))]);
        return true;
    }

    /// <summary>Does a move, undoes it, or does it again; see <see cref="MovedFrom"/>. Engine thread.</summary>
    /// <remarks>
    /// A place the world no longer lets it go - something under it moved, or went, since the drop
    /// was decided - is refused and kept quiet, as a despawn is: the capture after it shows where
    /// everything is.
    /// </remarks>
    private bool Move(World world, MoveChange moved, bool forward)
    {
        ulong entity = _editor.Now(moved.Entity);

        try
        {
            if (!moved.From.Done)
            {
                if (!forward)
                {
                    return false;
                }

                Transform? before = world.ReadTransform(entity);
                SceneId wasIn = world.SceneOf(entity);
                Placement was = world.Place(entity, _editor.Now(moved.To.Parent), _editor.Now(moved.To.Before), moved.KeepWorld);
                if (moved.To.Parent == 0 && moved.Into is { } into && world.SceneOf(entity) != into)
                {
                    IntoScene(world, entity, into);
                }

                moved.From.Record(was, before, world.ReadTransform(entity), wasIn);
                return true;
            }

            Placement to = forward ? moved.To : moved.From.Was;
            world.Place(entity, _editor.Now(to.Parent), _editor.Now(to.Before), keepWorld: false);

            // At the top, in the scene it went into, or back in the one it was in.
            if (to.Parent == 0 && (forward ? moved.Into : moved.From.WasIn) is { } scene && world.SceneOf(entity) != scene)
            {
                IntoScene(world, entity, scene);
            }

            if ((forward ? moved.From.After : moved.From.Before) is Transform transform)
            {
                world.WriteTransform(entity, transform);
            }

            return true;
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.InvalidPlacement)
        {
            return false;
        }
    }

    /// <summary>Writes a material file and reads it again. Engine thread.</summary>
    private bool Reread(World world, string path, string text)
    {
        _editor.Saver.Write(path, text);

        try
        {
            world.ReloadMaterial(path);
            return true;
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, "material", $"{path} could not be read again: {refused.Message}");
            return false;
        }
    }

    /// <summary>
    /// The material a change was made to, as it is now: a material file's found again by the
    /// file's path, since a file switched between Bevy's own surface and a shader since is another
    /// material; any other as it was. Engine thread.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="file">The material file, by its path under the asset root, or empty.</param>
    /// <param name="material">The material the change was made to.</param>
    private static MaterialId Filed(World world, string file, MaterialId material)
    {
        if (file.Length == 0)
        {
            return material;
        }

        try
        {
            return world.LoadMaterial(file);
        }
        catch (AbyssException)
        {
            // A file that can no longer be read: the write goes where it went, and is refused or not there.
            return material;
        }
    }

    /// <summary>
    /// Gives entities a material file's material, the first time recording what each had; or gives
    /// each back what it had. Engine thread.
    /// </summary>
    private bool Assign(World world, AssignChange assigned, bool forward)
    {
        CommandBuffer commands = world.CreateCommandBuffer();

        if (forward)
        {
            MaterialId material;
            try
            {
                material = world.LoadMaterial(assigned.File);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "material", $"{assigned.File} could not be given: {refused.Message}");
                return false;
            }

            List<Drawn> before = [];
            foreach (ulong entity in assigned.Entities)
            {
                // Drawn with something, or carrying a mesh or a material component to be - a Mesh
                // Material 3D from Add Component holds a material the engine did not make - or a UI
                // element or a sprite, which only a material running a game's shader draws.
                ulong now = _editor.Now(entity);
                MaterialId had = world.MaterialOf(now) ?? default;
                bool element = IsElement(world, now);
                bool sprite = !element && IsSprite(world, now);
                if (had.Value == 0 && world.MeshCarried(now) is null && !CarriesMaterial(world, now) && !element && !sprite)
                {
                    continue;
                }

                if ((element || sprite) && !material.RunsShader)
                {
                    string drawn = element ? "a UI element is drawn by a material running a UI shader" : "a sprite is drawn by a material running a sprite shader";
                    Log.Write(LogSeverity.Warning, "material", $"{assigned.File} runs Bevy's own surface, which draws meshes: {drawn}");
                    continue;
                }

                string file = had.Value == 0 ? string.Empty : world.PathOf(had);
                before.Add(new Drawn(entity, had, MaterialFiles.Is(file) ? file : string.Empty));
                commands.SetMaterial(now, material);
            }

            if (assigned.From.Before.Count == 0)
            {
                assigned.From.Record(before);
            }
        }
        else
        {
            foreach (Drawn had in assigned.From.Before)
            {
                ulong now = _editor.Now(had.Entity);
                if (had.File.Length == 0 && had.Material.Value == 0)
                {
                    // What it held the engine did not make, and comes back as a component's
                    // default does: none, or what it carried taken off.
                    Unmaterial(world, now);
                    continue;
                }

                MaterialId material = had.File.Length > 0 ? world.LoadMaterial(had.File) : had.Material;
                commands.SetMaterial(now, material);
            }
        }

        world.Apply(commands);
        return true;
    }

    /// <summary>Whether an entity carries a material component, whatever it holds. Engine thread.</summary>
    private static bool CarriesMaterial(World world, ulong entity)
    {
        ComponentId[] carried = world.ComponentsOf(entity);
        return carried.Any(id => world.NameOf(id) is MeshMaterialEditor.Standard or MeshMaterialEditor.Shaded);
    }

    /// <summary>Whether an entity is a UI element, laid out by Bevy's interface. Engine thread.</summary>
    private static bool IsElement(World world, ulong entity) =>
        world.ComponentByName("Node") is { } node && world.ComponentsOf(entity).Contains(node);

    /// <summary>Whether an entity is a sprite. Engine thread.</summary>
    private static bool IsSprite(World world, ulong entity) =>
        world.ComponentByName(SpriteEditor.Component) is { } sprite && world.ComponentsOf(entity).Contains(sprite);

    /// <summary>
    /// Gives an entity back the material component it had before a material was given: Bevy's own
    /// surface's, holding what a component's default holds, where it carried one. Engine thread.
    /// </summary>
    private static void Unmaterial(World world, ulong entity)
    {
        // A UI element had none: its material component goes.
        if (IsElement(world, entity))
        {
            if (world.ComponentByName(UiMaterialEditor.Component) is { } node)
            {
                world.RemoveComponent(entity, node);
            }

            return;
        }

        // A sprite had none: what keeps its material, which every sprite carries, holds none again.
        if (IsSprite(world, entity))
        {
            if (world.ComponentByName(SpriteEditor.MaterialComponent) is { } shading)
            {
                world.RemoveComponent(entity, shading);
                world.AddComponent(entity, shading);
            }

            return;
        }

        foreach (string name in (string[])[MeshMaterialEditor.Standard, MeshMaterialEditor.Shaded])
        {
            if (world.ComponentByName(name) is { } id)
            {
                world.RemoveComponent(entity, id);
            }
        }

        if (world.ComponentByName(MeshMaterialEditor.Standard) is { } standard)
        {
            world.AddComponent(entity, standard);
        }
    }

    /// <summary>
    /// Gives entities a mesh, the first time recording what each carried; or gives each back what
    /// it carried. What each is drawn with stays. Engine thread.
    /// </summary>
    private bool GiveMesh(World world, MeshChange meshed, bool forward)
    {
        CommandBuffer commands = world.CreateCommandBuffer();

        if (forward)
        {
            MeshId? found;
            try
            {
                found = Resolve(world, meshed.Key);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "mesh", $"{meshed.Key} could not be given: {refused.Message}");
                return false;
            }

            if (found is not MeshId mesh)
            {
                Log.Write(LogSeverity.Warning, "mesh", $"{meshed.Key} could not be given: no mesh is called that");
                return false;
            }

            List<Meshed> before = [];
            foreach (ulong entity in meshed.Entities)
            {
                ulong now = _editor.Now(entity);
                if (world.MeshCarried(now) is not MeshId had)
                {
                    continue;
                }

                before.Add(new Meshed(entity, had));
                commands.SetMesh(now, mesh, default);
            }

            meshed.From.Record(before);
        }
        else
        {
            foreach (Meshed had in meshed.From.Before)
            {
                commands.SetMesh(_editor.Now(had.Entity), had.Mesh, default);
            }
        }

        world.Apply(commands);
        return true;
    }

    /// <summary>
    /// A mesh by what a scene names it: a built-in one's name, or a model's mesh's path and label;
    /// null for a name nothing has. Engine thread.
    /// </summary>
    private static MeshId? Resolve(World world, string key) =>
        key.Contains('#', StringComparison.Ordinal) ? world.LoadMesh(key) : world.MeshByName(key);

    /// <summary>The layer an entity is on, Default for one gone.</summary>
    private static int Layer(World world, ulong entity)
    {
        try
        {
            return world.LayerOf(entity);
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            return LayerSettings.Default;
        }
    }

    /// <summary>
    /// Picks what <paramref name="entity"/> says once a capture has it, with whatever else the change
    /// it is part of makes or brings back.
    /// </summary>
    private void PickWhen(Func<ulong> entity)
    {
        if (_gathering is { } gathering)
        {
            gathering.Add(entity);
            return;
        }

        _editor.PickOnceCaptured([entity]);
    }

    /// <summary>
    /// Runs a write to the world whose only expected failure is that its entity is gone. Any other error,
    /// a panic above all, still reaches the engine thread's queue, which reports it.
    /// </summary>
    internal static void Quietly(Action write)
    {
        try
        {
            write();
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            // The entity was despawned in between. The capture after this one no longer lists it.
        }
    }
}
