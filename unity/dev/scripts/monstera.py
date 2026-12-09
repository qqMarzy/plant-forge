# Монстера только из параметров конструктора: короткий толстый стебель, листья на длинных черешках
# с изломом у пластины; нижние (первые) листья цельные, верхние — с разрезами и отверстиями.
import json, sys

def monstera(id_='monstera', name='Монстера'):
    leaf = {
        'attach': 'nodes', 'from': 0.0, 'to': 1.0, 'perNode': 1, 'turn': {'v': 160, 'var': 0.08},
        'angle': {'v': 40, 'var': 0.15, 'curve': [[0, 1.55], [1, 0.5]]},
        'length': {'v': 0.95, 'var': 0.1, 'curve': [[0, 0.42], [0.45, 0.85], [1, 1]]},
        'petiole': 0.5, 'petioleWidth': 0.0065, 'thickness': 0.03,
        'width': 0.46, 'widest': 0.4, 'pointy': 0.3, 'acumen': 0.25,
        'heart': {'v': 0.6, 'var': 0.1}, 'sinus': 0.18,
        'splits': {'v': 8, 'var': 0.1, 'curve': [[0, 0], [0.3, 0.35], [0.6, 0.85], [1, 1]]},
        'splitDepth': {'v': 0.72, 'var': 0.12}, 'splitWidth': 0.22,
        'holes': {'v': 6, 'var': 0.1, 'curve': [[0, 0], [0.4, 0.3], [0.7, 0.9], [1, 1]]},
        'holeSize': {'v': 0.45, 'var': 0.15}, 'holePos': 0.22, 'holeLen': 0.65,
        'cutJitter': 0.4, 'veinAngle': 64, 'veinCurve': 0.35, 'relief': 0.45, 'veins': 0.5,
        'petioleBend': {'v': 34, 'var': 0.3}, 'bladeAngle': {'v': 55, 'var': 0.25},
        'droop': {'v': 14, 'var': 0.3}, 'fold': 0.1, 'curl': 0.03, 'wave': 0.1, 'lateral': {'v': 0, 'var': 0.05}, 'asym': 0.04,
        'delay': 0.4, 'duration': 3.5, 'irregular': 0.3,
        'color': '#2d5426', 'colorLight': '#5e8648', 'colorYoung': '#7fae4f',
        'gloss': 0.35, 'sharp': 0.55, 'sheen': 0.05, 'colorVar': 0.15, 'shade': 0.35, 'sway': 0.35,
    }
    return {
        'format': 'plant-forge/species@1', 'id': id_, 'name': name,
        'about': 'Монстера деликатесная: короткий толстый стебель, листья на длинных черешках с изломом у пластины. '
                 'Первые листья цельные сердцевидные, следующие — с разрезами от края и рядами отверстий вдоль жилки',
        'root': {
            'id': 'ms-stem', 'type': 'axis', 'name': 'Стебель',
            'params': {'length': 0.2, 'internodes': 9, 'spacing': -0.25, 'thickness': 0.02, 'tip': 0.75, 'flare': 0.15,
                       'swell': 0.3, 'cap': 0.5, 'curvature': {'v': 22, 'var': 0.3}, 'gravity': 0.05, 'wobble': 10, 'nod': 6,
                       'delay': 0, 'duration': 30, 'colorBase': '#5b6a3a', 'color': '#6b7d44', 'colorYoung': '#8ea25a', 'sway': 0.1},
            'children': [{'id': 'ms-leaf', 'type': 'leaf', 'name': 'Лист', 'params': leaf, 'children': []}],
        },
    }

if __name__ == '__main__':
    out = sys.argv[1]
    json.dump(monstera(), open(out, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print(out)
