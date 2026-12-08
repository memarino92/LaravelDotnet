<?php
declare(strict_types=1);

use Doctrine\Inflector\Rules\English\Inflectible;
use Doctrine\Inflector\Rules\English\Uninflected;

foreach (['WordInflector', 'Word', 'Pattern', 'Substitution', 'Transformation', 'Inflectible', 'Uninflected'] as $name) {
    require $argv[1].'/'.$name.'.php';
}
$rules = ['uninflected' => [], 'irregular' => [], 'transformations' => []];
foreach (Uninflected::getSingular() as $pattern) {
    $rules['uninflected'][] = $pattern->getPattern();
}
// Doctrine keys by singular word before flipping the substitutions.
$plurals = [];
foreach (Inflectible::getIrregular() as $pair) {
    $plurals[$pair->getFrom()->getWord()] = $pair->getTo()->getWord();
}
$rules['irregular'] = array_flip($plurals);
foreach (Inflectible::getSingular() as $rule) {
    $rules['transformations'][] = [$rule->getPattern()->getPattern(), $rule->getReplacement()];
}
file_put_contents($argv[2], json_encode($rules, JSON_PRETTY_PRINT | JSON_THROW_ON_ERROR)."\n");
