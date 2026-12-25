// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace GUO.Notatree.Skills
{
    /// <summary>Which skills a list shows; what is null does not matter.</summary>
    internal sealed record SkillFilter(bool Mine = false, string Text = "", int? Domain = null, SkillLayer? Layer = null,
        SkillAttr? Attr = null, SkillDifficulty? Difficulty = null);

    /// <summary>A skill whose own practice moved, in tenths. It is new when the character had nothing of it.</summary>
    internal readonly record struct SkillStep(SkillDef Skill, ushort From, ushort To, bool IsNew);

    /// <summary>
    /// The shard's skills as the client knows them: the catalog, and what the character has of it. Pure:
    /// no engine, so <c>tools/notatree_tests</c> checks it.
    /// </summary>
    internal sealed class SkillBook
    {
        /// <summary>The most a skill can be worth, in tenths.</summary>
        public const ushort Cap = 1000;

        private const uint Whole = 10_000;

        private readonly SortedDictionary<ushort, SkillState> _states = new();
        private SortedDictionary<ushort, SkillDef> _skills = new();
        private SortedDictionary<int, SkillNews.Piece> _pieces = new();
        private HashSet<ushort> _usable;

        /// <summary>The hash of the catalog, 0 while there is none.</summary>
        public uint Hash { get; private set; }

        /// <summary>Practice above this wears off without use, in tenths.</summary>
        public ushort DecayFloor { get; private set; }

        public IReadOnlyList<SkillDomain> Domains { get; private set; } = Array.Empty<SkillDomain>();

        public IReadOnlyCollection<SkillDef> Skills => _skills.Values;

        /// <summary>Whether the shard said what the character has.</summary>
        public bool HasStates { get; private set; }

        public SkillDef Skill(ushort id) => _skills.GetValueOrDefault(id);

        public SkillState State(ushort id) => _states.TryGetValue(id, out SkillState state) ? state : new SkillState(id, 0, 0, 0, Cap, SkillLock.Up);

        /// <summary>Forgets the character, not the catalog: the next one may well be of the same shard.</summary>
        public void Leave()
        {
            _states.Clear();
            _pieces.Clear();
            _usable = null;
            HasStates = false;
        }

        /// <summary>Takes what the shard says. False when it does not hold together, and then it changes nothing.</summary>
        public bool Take(SkillNews news, List<SkillStep> steps = null)
        {
            switch (news)
            {
                case SkillNews.UpToDate now:
                    return now.Hash == Hash;
                case SkillNews.Piece piece:
                    return Take(piece);
                case SkillNews.All all:
                    _states.Clear();
                    foreach (SkillState state in all.States)
                        _states[state.Id] = state;
                    HasStates = true;
                    return true;
                case SkillNews.Changed changed:
                    foreach (SkillState now in changed.States)
                    {
                        SkillState was = State(now.Id);
                        _states[now.Id] = now;
                        if (was.Base != now.Base && Skill(now.Id) is { } skill)
                            steps?.Add(new SkillStep(skill, was.Base, now.Base, was.Base == 0 && was.Peak == 0));
                    }
                    return true;
                case SkillNews.Usable usable:
                    _usable = usable.Skills.ToHashSet();
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The catalog comes in pieces, and is the client's once all of them are here.</summary>
        private bool Take(SkillNews.Piece piece)
        {
            if (_pieces.Count > 0 && (_pieces.First().Value.Hash != piece.Hash || _pieces.First().Value.Count != piece.Count))
                _pieces.Clear();
            _pieces[piece.Index] = piece;
            if (_pieces.Count < piece.Count)
                return true;

            SortedDictionary<int, SkillNews.Piece> pieces = _pieces;
            _pieces = new();
            List<SkillDomain> domains = pieces.Values.SelectMany(p => p.Domains).ToList();
            var skills = new SortedDictionary<ushort, SkillDef>();
            foreach (SkillDef skill in pieces.Values.SelectMany(p => p.Skills))
                if (skill.Domain >= domains.Count || !skills.TryAdd(skill.Id, skill))
                    return false;
            foreach (SkillDef skill in skills.Values)
                if (skill.Parent is ushort parent && skills.GetValueOrDefault(parent) is not { Layer: SkillLayer.Trunk }
                    || skill.Sources.Any(source => source.Skill == skill.Id || !skills.ContainsKey(source.Skill)))
                    return false;
            (_skills, Domains, Hash, DecayFloor) = (skills, domains, piece.Hash, piece.DecayFloor);
            return true;
        }

        // --- what a skill is worth ------------------------------------------------------------------

        /// <summary>What a source gives a skill, in tenths. Only the source's own practice counts, as the shard has it.</summary>
        public ushort Given(SkillSource source) => (ushort) (Math.Min(State(source.Skill).Base, Cap) * (uint) source.Factor / Whole);

        /// <summary>
        /// The source a skill is worth the most by, or null when the character's own practice is worth as
        /// much. The shard says what a skill is worth only once the character has something of it, so
        /// this counts it as the shard does.
        /// </summary>
        public SkillSource? Lender(SkillDef skill)
        {
            SkillSource? best = null;
            ushort most = State(skill.Id).Base;
            foreach (SkillSource source in skill.Sources)
                if (Given(source) > most)
                    (best, most) = (source, Given(source));
            return best;
        }

        /// <summary>What a check of the skill counts, in tenths: the character's own practice, or what another skill lends it.</summary>
        public ushort Worth(SkillDef skill) => Lender(skill) is { } source ? Given(source) : Math.Max(State(skill.Id).Base, State(skill.Id).Effective);

        /// <summary>The skills that are worth a part of this one, those that get the most of it first.</summary>
        public List<(SkillDef Skill, ushort Factor)> Heirs(ushort id) => _skills.Values
            .SelectMany(skill => skill.Sources.Where(source => source.Skill == id).Select(source => (skill, source.Factor)))
            .OrderByDescending(heir => heir.Factor)
            .ToList();

        /// <summary>Whether the player can use it by asking. Until the shard says which, it is what the catalog calls an action.</summary>
        public bool CanUse(SkillDef skill) => _usable?.Contains(skill.Id) ?? skill.Kind == SkillKind.Active;

        // --- finding one ----------------------------------------------------------------------------

        /// <summary>
        /// The skills a filter lets through: the character's own with the best first, the catalog's by
        /// domain, each trunk with its specialties under it.
        /// </summary>
        public List<SkillDef> Find(SkillFilter filter)
        {
            string[] words = Plain(filter.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            IEnumerable<SkillDef> found = _skills.Values.Where(skill =>
                (!filter.Mine || State(skill.Id).IsMine)
                && (filter.Domain == null || skill.Domain == filter.Domain)
                && (filter.Layer == null || skill.Layer == filter.Layer)
                && (filter.Attr == null || skill.Attr == filter.Attr)
                && (filter.Difficulty == null || skill.Difficulty == filter.Difficulty)
                && (words.Length == 0 || words.All(Plain(Words(skill)).Contains)));
            return (filter.Mine
                ? found.OrderByDescending(Worth).ThenBy(skill => Plain(skill.Name), StringComparer.Ordinal)
                : found.OrderBy(skill => skill.Domain).ThenBy(skill => skill.Parent ?? skill.Id).ThenBy(skill => skill.Layer).ThenBy(skill => skill.Id)).ToList();
        }

        /// <summary>The words a search looks through.</summary>
        private string Words(SkillDef skill) =>
            $"{skill.Name} {skill.Role} {Domains[skill.Domain].Name} {(skill.Parent is ushort parent ? Skill(parent).Name : "")}";

        /// <summary>The one skill a player or an agent names, by its number, its slug or its name, or the start of it.</summary>
        public List<SkillDef> Named(string name)
        {
            string plain = Plain(name).Trim();
            if (ushort.TryParse(plain, out ushort id) && Skill(id) is { } numbered)
                return new List<SkillDef> { numbered };
            List<SkillDef> exact = _skills.Values.Where(s => s.Slug == plain || Plain(s.Name) == plain).ToList();
            return exact.Count > 0 || plain == "" ? exact : _skills.Values.Where(s => Plain(s.Name).StartsWith(plain, StringComparison.Ordinal)).ToList();
        }

        /// <summary>A text in small letters with no accents, so that "pocao" finds a "Poção".</summary>
        public static string Plain(string text) => string.Concat((text ?? "").ToLowerInvariant().Select(letter => letter switch
        {
            'á' or 'à' or 'â' or 'ã' or 'ä' => 'a',
            'é' or 'è' or 'ê' or 'ë' => 'e',
            'í' or 'ì' or 'î' or 'ï' => 'i',
            'ó' or 'ò' or 'ô' or 'õ' or 'ö' => 'o',
            'ú' or 'ù' or 'û' or 'ü' => 'u',
            'ç' => 'c',
            'ñ' => 'n',
            _ => letter,
        }));

        /// <summary>Tenths of a point as Brazilians write them: <c>12,3</c>.</summary>
        public static string Points(int tenths) => $"{tenths / 10},{Math.Abs(tenths % 10)}";
    }
}
