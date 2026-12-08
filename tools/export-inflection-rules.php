<?php
declare(strict_types=1);

use Doctrine\Inflector\Rules\English\Inflectible;
use Doctrine\Inflector\Rules\English\Uninflected;

foreach (['WordInflector', 'Word', 'Pattern', 'Substitution', 'Transformation', 'Inflectible', 'Uninflected'] as $name) {
    require $argv[1].'/'.$name.'.php';
}
function rules(iterable $uninflected, array $irregular, iterable $transformations): array
{
    $result = ['uninflected' => [], 'irregular' => $irregular, 'transformations' => []];
    foreach ($uninflected as $pattern) $result['uninflected'][] = $pattern->getPattern();
    foreach ($transformations as $rule) {
        $result['transformations'][] = [$rule->getPattern()->getPattern(), $rule->getReplacement()];
    }
    return $result;
}
// Doctrine keys by singular word before flipping the substitutions.
$plurals = [];
foreach (Inflectible::getIrregular() as $pair) {
    $plurals[$pair->getFrom()->getWord()] = $pair->getTo()->getWord();
}
$rules = [
    'singular' => rules(Uninflected::getSingular(), array_flip($plurals), Inflectible::getSingular()),
    'plural' => rules(Uninflected::getPlural(), $plurals, Inflectible::getPlural()),
];
file_put_contents($argv[2], json_encode($rules, JSON_PRETTY_PRINT | JSON_THROW_ON_ERROR)."\n");
